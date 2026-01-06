using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using SubscriptionConverter.Models;
using SubscriptionConverter.Services;

namespace SubscriptionConverter;

public partial class MainWindow : Window
{
    private readonly SubscriptionParser _parser;
    private readonly ClashConfigGenerator _generator;
    private string _lastGeneratedYaml = string.Empty;
    private ObservableCollection<ProxyNodeViewModel> _nodes = new();
    private ObservableCollection<ProxyGroupViewModel> _groups = new();
    private ProxyGroupViewModel? _selectedGroup;

    public MainWindow()
    {
        InitializeComponent();
        _parser = new SubscriptionParser();
        _generator = new ClashConfigGenerator();
        lstNodes.ItemsSource = _nodes;
        groupsContainer.ItemsSource = _groups;

        InitializeDefaultGroups();
        UpdateGroupCount();
    }

    private const string MainProxyGroupName = "🔰 选择节点";

    private void InitializeDefaultGroups()
    {
        // 主选择节点分组 - 只包含DIRECT，用户添加的代理节点会加到这里
        var mainGroup = new ProxyGroupViewModel { Name = MainProxyGroupName, Type = "select" };
        mainGroup.Nodes.Add("DIRECT");
        _groups.Add(mainGroup);

        // 其他分组 - 默认包含"选择节点"和DIRECT
        var otherGroups = new[]
        {
            "🌩️ Cloudflare",
            "☁️ OneDrive",
            "🎓学术网站",
            "🇨🇳 国内网站",
            "🛑 拦截广告",
            "🐟 漏网之鱼"
        };

        foreach (var name in otherGroups)
        {
            var group = new ProxyGroupViewModel { Name = name, Type = "select" };
            group.Nodes.Add(MainProxyGroupName);
            group.Nodes.Add("DIRECT");
            _groups.Add(group);
        }

        _selectedGroup = _groups[0];
    }

    private void UpdateGroupCount()
    {
        txtGroupCount.Text = _groups.Count > 0 ? $"({_groups.Count} 个分组)" : "";
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            MaximizeButton_Click(sender, e);
        }
        else
        {
            DragMove();
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            WindowState = WindowState.Normal;
            MaximizeButton.Content = "\uE739";
        }
        else
        {
            WindowState = WindowState.Maximized;
            MaximizeButton.Content = "\uE923";
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void BtnParse_Click(object sender, RoutedEventArgs e)
    {
        var input = txtSubscriptionUrl.Text.Trim();
        if (string.IsNullOrEmpty(input))
        {
            UpdateStatus("请输入订阅链接", isError: true);
            return;
        }

        // 检测是否为 URL，如果是则尝试下载
        if (input.StartsWith("http://") || input.StartsWith("https://"))
        {
            _ = ParseUrlAsync(input);
        }
        else
        {
            ParseInput(input);
        }
    }

    private async Task ParseUrlAsync(string url)
    {
        try
        {
            UpdateStatus("正在下载配置...");
            btnParse.IsEnabled = false;

            using var client = new System.Net.Http.HttpClient();
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.Add("User-Agent", "ClashForWindows/0.20.0");

            var content = await client.GetStringAsync(url);

            // 检测是否为 Clash 配置
            if (content.Contains("proxies:") || content.Contains("proxy-groups:"))
            {
                ImportClashConfig(content, "远程配置");
            }
            else
            {
                // 尝试作为订阅链接解析
                txtSubscriptionUrl.Text = content;
                ParseInput(content);
            }
        }
        catch (Exception ex)
        {
            UpdateStatus($"下载失败: {ex.Message}", isError: true);
        }
        finally
        {
            btnParse.IsEnabled = true;
        }
    }

    private void BtnImportConfig_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "Clash配置文件|*.yaml;*.yml|所有文件|*.*",
            Title = "选择Clash配置文件"
        };

        if (dialog.ShowDialog() == true)
        {
            try
            {
                var content = File.ReadAllText(dialog.FileName);
                var fileName = Path.GetFileName(dialog.FileName);

                if (IsClashConfig(content, dialog.FileName))
                {
                    ImportClashConfig(content, fileName);
                }
                else
                {
                    UpdateStatus($"不是有效的Clash配置文件: {fileName}", isError: true);
                }
            }
            catch (Exception ex)
            {
                UpdateStatus($"导入失败: {ex.Message}", isError: true);
            }
        }
    }

    private void ParseInput(string input)
    {
        try
        {
            UpdateStatus("正在解析...");

            var proxies = _parser.ParseUrls(input);
            if (proxies.Count == 0)
            {
                UpdateStatus("未能解析任何有效节点", isError: true);
                _nodes.Clear();
                btnPreview.IsEnabled = false;
                btnSave.IsEnabled = false;
                txtNodeCount.Text = "";
                return;
            }

            _nodes.Clear();
            foreach (var proxy in proxies)
            {
                _nodes.Add(new ProxyNodeViewModel(proxy));
            }

            txtNodeCount.Text = $"({proxies.Count} 个节点)";
            btnPreview.IsEnabled = true;
            btnSave.IsEnabled = true;
            UpdateStatus($"成功解析 {proxies.Count} 个节点");
        }
        catch (Exception ex)
        {
            UpdateStatus($"解析失败: {ex.Message}", isError: true);
            _nodes.Clear();
            btnPreview.IsEnabled = false;
            btnSave.IsEnabled = false;
            txtNodeCount.Text = "";
        }
    }

    private void BtnPreview_Click(object sender, RoutedEventArgs e)
    {
        if (_nodes.Count == 0 && _groups.Count == 0)
        {
            UpdateStatus("没有可用节点或分组", isError: true);
            return;
        }

        try
        {
            var proxies = _nodes.Select(n => n.ToProxyNode()).ToList();
            var groups = _groups.Select(g => g.ToGroupInfo()).ToList();
            _lastGeneratedYaml = _generator.GenerateConfig(proxies, groups);

            var previewWindow = new PreviewWindow(_lastGeneratedYaml)
            {
                Owner = this
            };

            if (previewWindow.ShowDialog() == true && previewWindow.Applied && previewWindow.ModifiedContent != null)
            {
                // 解析修改后的 YAML 并更新 UI
                ApplyModifiedConfig(previewWindow.ModifiedContent);
            }
            else
            {
                UpdateStatus($"配置预览完成 - {_nodes.Count} 个节点, {_groups.Count} 个分组");
            }
        }
        catch (Exception ex)
        {
            UpdateStatus($"生成失败: {ex.Message}", isError: true);
        }
    }

    private void ApplyModifiedConfig(string yaml)
    {
        try
        {
            var result = _generator.ParseConfig(yaml);
            if (result == null)
            {
                UpdateStatus("解析修改后的配置失败", isError: true);
                return;
            }

            var (parsedProxies, parsedGroups) = result.Value;

            // 更新节点列表
            _nodes.Clear();
            foreach (var proxy in parsedProxies)
            {
                _nodes.Add(new ProxyNodeViewModel(proxy));
            }
            txtNodeCount.Text = _nodes.Count > 0 ? $"({_nodes.Count} 个节点)" : "";

            // 更新分组列表
            _groups.Clear();
            foreach (var groupInfo in parsedGroups)
            {
                var group = new ProxyGroupViewModel
                {
                    Name = groupInfo.Name,
                    Type = groupInfo.Type
                };
                foreach (var nodeName in groupInfo.Nodes)
                {
                    group.Nodes.Add(nodeName);
                }
                _groups.Add(group);
            }
            UpdateGroupCount();

            // 更新保存的 YAML
            _lastGeneratedYaml = yaml;

            btnPreview.IsEnabled = _nodes.Count > 0 || _groups.Count > 0;
            btnSave.IsEnabled = _nodes.Count > 0 || _groups.Count > 0;

            UpdateStatus($"已应用修改 - {_nodes.Count} 个节点, {_groups.Count} 个分组");
        }
        catch (Exception ex)
        {
            UpdateStatus($"应用修改失败: {ex.Message}", isError: true);
        }
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_nodes.Count == 0 && _groups.Count == 0)
        {
            UpdateStatus("没有可用节点或分组", isError: true);
            return;
        }

        try
        {
            var proxies = _nodes.Select(n => n.ToProxyNode()).ToList();
            var groups = _groups.Select(g => g.ToGroupInfo()).ToList();
            _lastGeneratedYaml = _generator.GenerateConfig(proxies, groups);
        }
        catch (Exception ex)
        {
            UpdateStatus($"生成失败: {ex.Message}", isError: true);
            return;
        }

        var dialog = new SaveFileDialog
        {
            Filter = "YAML文件|*.yaml;*.yml|所有文件|*.*",
            DefaultExt = ".yaml",
            FileName = "clash_config.yaml"
        };

        if (dialog.ShowDialog() == true)
        {
            try
            {
                File.WriteAllText(dialog.FileName, _lastGeneratedYaml);
                UpdateStatus($"已保存到: {dialog.FileName}");
            }
            catch (Exception ex)
            {
                UpdateStatus($"保存失败: {ex.Message}", isError: true);
            }
        }
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e)
    {
        txtSubscriptionUrl.Clear();
        _nodes.Clear();
        _groups.Clear();
        _lastGeneratedYaml = string.Empty;
        btnPreview.IsEnabled = false;
        btnSave.IsEnabled = false;
        txtNodeCount.Text = "";
        UpdateGroupCount();
        UpdateStatus("已清空");
    }

    private static string GetConfigFilePath()
    {
        var configDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config");
        if (!Directory.Exists(configDir))
            Directory.CreateDirectory(configDir);
        return Path.Combine(configDir, "config.json");
    }

    private void BtnSaveConfig_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var config = new SavedConfig
            {
                Nodes = _nodes.Select(n => n.ToProxyNode()).ToList(),
                Groups = _groups.Select(g => g.ToGroupInfo()).ToList()
            };

            var json = System.Text.Json.JsonSerializer.Serialize(config, new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true
            });

            File.WriteAllText(GetConfigFilePath(), json);
            UpdateStatus($"配置已保存 - {_nodes.Count} 个节点, {_groups.Count} 个分组");
        }
        catch (Exception ex)
        {
            UpdateStatus($"保存配置失败: {ex.Message}", isError: true);
        }
    }

    private void BtnLoadConfig_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var configPath = GetConfigFilePath();
            if (!File.Exists(configPath))
            {
                UpdateStatus("没有找到已保存的配置", isError: true);
                return;
            }

            var json = File.ReadAllText(configPath);
            var config = System.Text.Json.JsonSerializer.Deserialize<SavedConfig>(json);

            if (config == null)
            {
                UpdateStatus("配置文件格式错误", isError: true);
                return;
            }

            // 加载节点
            _nodes.Clear();
            foreach (var proxy in config.Nodes)
            {
                _nodes.Add(new ProxyNodeViewModel(proxy));
            }
            txtNodeCount.Text = _nodes.Count > 0 ? $"({_nodes.Count} 个节点)" : "";

            // 加载分组
            _groups.Clear();
            foreach (var groupInfo in config.Groups)
            {
                var group = new ProxyGroupViewModel
                {
                    Name = groupInfo.Name,
                    Type = groupInfo.Type
                };
                foreach (var nodeName in groupInfo.Nodes)
                {
                    group.Nodes.Add(nodeName);
                }
                _groups.Add(group);
            }
            UpdateGroupCount();

            btnPreview.IsEnabled = _nodes.Count > 0 || _groups.Count > 0;
            btnSave.IsEnabled = _nodes.Count > 0 || _groups.Count > 0;

            UpdateStatus($"配置已加载 - {_nodes.Count} 个节点, {_groups.Count} 个分组");
        }
        catch (Exception ex)
        {
            UpdateStatus($"加载配置失败: {ex.Message}", isError: true);
        }
    }

    private void InputCard_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetDataPresent(DataFormats.Text))
        {
            e.Effects = DragDropEffects.Copy;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void InputCard_Drop(object sender, DragEventArgs e)
    {
        try
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                var files = (string[])e.Data.GetData(DataFormats.FileDrop)!;
                if (files.Length > 0)
                {
                    var filePath = files[0];
                    var fileName = Path.GetFileName(filePath);
                    var content = File.ReadAllText(filePath);

                    // 检测是否为 Clash 配置文件
                    if (IsClashConfig(content, filePath))
                    {
                        ImportClashConfig(content, fileName);
                    }
                    else
                    {
                        txtSubscriptionUrl.Text = content;
                        UpdateStatus($"已导入文件: {fileName}");
                        ParseInput(content);
                    }
                }
            }
            else if (e.Data.GetDataPresent(DataFormats.Text))
            {
                var text = (string)e.Data.GetData(DataFormats.Text)!;
                txtSubscriptionUrl.Text = text;
                ParseInput(text);
            }
        }
        catch (Exception ex)
        {
            UpdateStatus($"导入失败: {ex.Message}", isError: true);
        }
    }

    private static bool IsClashConfig(string content, string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLower();
        if (ext == ".yaml" || ext == ".yml")
        {
            // 检查是否包含 Clash 配置的关键字段
            return content.Contains("proxies:") || content.Contains("proxy-groups:");
        }
        return false;
    }

    private void ImportClashConfig(string content, string fileName)
    {
        try
        {
            var result = _generator.ParseConfig(content);
            if (result == null)
            {
                UpdateStatus($"解析 Clash 配置失败: {fileName}", isError: true);
                return;
            }

            var (parsedProxies, parsedGroups) = result.Value;

            // 更新节点列表
            _nodes.Clear();
            foreach (var proxy in parsedProxies)
            {
                _nodes.Add(new ProxyNodeViewModel(proxy));
            }
            txtNodeCount.Text = _nodes.Count > 0 ? $"({_nodes.Count} 个节点)" : "";

            // 更新分组列表
            _groups.Clear();
            foreach (var groupInfo in parsedGroups)
            {
                var group = new ProxyGroupViewModel
                {
                    Name = groupInfo.Name,
                    Type = groupInfo.Type
                };
                foreach (var nodeName in groupInfo.Nodes)
                {
                    group.Nodes.Add(nodeName);
                }
                _groups.Add(group);
            }
            UpdateGroupCount();

            btnPreview.IsEnabled = _nodes.Count > 0 || _groups.Count > 0;
            btnSave.IsEnabled = _nodes.Count > 0 || _groups.Count > 0;

            UpdateStatus($"已导入 Clash 配置: {fileName} - {_nodes.Count} 个节点, {_groups.Count} 个分组");
        }
        catch (Exception ex)
        {
            UpdateStatus($"导入 Clash 配置失败: {ex.Message}", isError: true);
        }
    }

    private void ListBox_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ListBox listBox)
        {
            var scrollViewer = GetScrollViewer(listBox);
            if (scrollViewer != null)
            {
                scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset - e.Delta / 3.0);
                e.Handled = true;
            }
        }
    }

    private void ScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ScrollViewer scrollViewer)
        {
            scrollViewer.ScrollToVerticalOffset(scrollViewer.VerticalOffset - e.Delta / 3.0);
            e.Handled = true;
        }
    }

    private static ScrollViewer? GetScrollViewer(DependencyObject o)
    {
        if (o is ScrollViewer sv) return sv;

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
        {
            var child = VisualTreeHelper.GetChild(o, i);
            var result = GetScrollViewer(child);
            if (result != null) return result;
        }
        return null;
    }

    #region Node List Events

    private void NodeContextMenu_Opened(object sender, RoutedEventArgs e)
    {
        menuAddToGroup.Items.Clear();

        var menuItemStyle = (Style)FindResource("DarkMenuItemStyle");
        foreach (var group in _groups)
        {
            var menuItem = new MenuItem { Header = group.Name, Tag = group, Style = menuItemStyle };
            menuItem.Click += AddToGroupMenuItem_Click;
            menuAddToGroup.Items.Add(menuItem);
        }

        menuAddToGroup.IsEnabled = _groups.Count > 0 && lstNodes.SelectedItems.Count > 0;
    }

    private void AddToGroupMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem menuItem && menuItem.Tag is ProxyGroupViewModel group)
        {
            var selectedNodes = lstNodes.SelectedItems.Cast<ProxyNodeViewModel>().ToList();
            var addedCount = 0;

            foreach (var node in selectedNodes)
            {
                if (!group.Nodes.Contains(node.Name))
                {
                    group.Nodes.Add(node.Name);
                    addedCount++;
                }
            }

            group.NotifyNodeCountChanged();

            if (addedCount > 0)
            {
                UpdateStatus($"已添加 {addedCount} 个节点到分组: {group.Name}");
            }
            else
            {
                UpdateStatus($"选中的节点已在分组 {group.Name} 中");
            }
        }
    }

    private void DeleteSelectedNodes_Click(object sender, RoutedEventArgs e)
    {
        var selectedNodes = lstNodes.SelectedItems.Cast<ProxyNodeViewModel>().ToList();
        if (selectedNodes.Count == 0)
        {
            UpdateStatus("请先选择节点", isError: true);
            return;
        }

        foreach (var node in selectedNodes)
        {
            _nodes.Remove(node);
        }

        txtNodeCount.Text = _nodes.Count > 0 ? $"({_nodes.Count} 个节点)" : "";
        if (_nodes.Count == 0)
        {
            btnPreview.IsEnabled = _groups.Count > 0;
            btnSave.IsEnabled = _groups.Count > 0;
        }
        UpdateStatus($"已删除 {selectedNodes.Count} 个节点");
    }

    private void NodeName_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // 双击时不处理，让双击事件触发
        if (e.ClickCount == 2)
        {
            return;
        }

        if (sender is TextBox textBox && textBox.IsReadOnly)
        {
            var listBoxItem = FindParent<ListBoxItem>(textBox);
            if (listBoxItem != null)
            {
                var index = lstNodes.ItemContainerGenerator.IndexFromContainer(listBoxItem);

                if (Keyboard.Modifiers == ModifierKeys.Control)
                {
                    // Ctrl+点击：切换选中状态
                    listBoxItem.IsSelected = !listBoxItem.IsSelected;
                }
                else if (Keyboard.Modifiers == ModifierKeys.Shift)
                {
                    // Shift+点击：范围选择
                    // 找到第一个已选中项的索引作为起点
                    var anchorIndex = -1;
                    for (int i = 0; i < lstNodes.Items.Count; i++)
                    {
                        if (lstNodes.ItemContainerGenerator.ContainerFromIndex(i) is ListBoxItem item && item.IsSelected)
                        {
                            anchorIndex = i;
                            break;
                        }
                    }

                    if (anchorIndex < 0)
                    {
                        // 没有选中项，当前项作为起点
                        listBoxItem.IsSelected = true;
                    }
                    else
                    {
                        // 有选中项，从第一个选中项到当前项范围选择
                        lstNodes.SelectedItems.Clear();
                        var start = Math.Min(anchorIndex, index);
                        var end = Math.Max(anchorIndex, index);
                        for (int i = start; i <= end; i++)
                        {
                            if (lstNodes.ItemContainerGenerator.ContainerFromIndex(i) is ListBoxItem item)
                            {
                                item.IsSelected = true;
                            }
                        }
                    }
                }
                else
                {
                    // 普通点击：单选
                    lstNodes.SelectedItems.Clear();
                    listBoxItem.IsSelected = true;
                }

                lstNodes.Focus();
                e.Handled = true;
            }
        }
    }

    private string? _editingNodeOldName;

    private void NodeName_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is TextBox textBox)
        {
            _editingNodeOldName = textBox.Text;
            textBox.IsReadOnly = false;
            textBox.Focus();
            textBox.SelectAll();
            e.Handled = true;
        }
    }

    private static T? FindParent<T>(DependencyObject child) where T : DependencyObject
    {
        var parent = VisualTreeHelper.GetParent(child);
        while (parent != null)
        {
            if (parent is T found)
                return found;
            parent = VisualTreeHelper.GetParent(parent);
        }
        return null;
    }

    private void NodeName_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox textBox)
        {
            textBox.IsReadOnly = true;

            // 同步更新分组中的节点名称
            if (_editingNodeOldName != null && _editingNodeOldName != textBox.Text)
            {
                var newName = textBox.Text;
                foreach (var group in _groups)
                {
                    var index = group.Nodes.IndexOf(_editingNodeOldName);
                    if (index >= 0)
                    {
                        group.Nodes[index] = newName;
                    }
                }
                _editingNodeOldName = null;
            }
        }
    }

    private void NodeName_KeyDown(object sender, KeyEventArgs e)
    {
        if (sender is TextBox textBox)
        {
            if (e.Key == Key.Enter || e.Key == Key.Escape)
            {
                textBox.IsReadOnly = true;
                lstNodes.Focus();
                e.Handled = true;
            }
        }
    }

    private void DeleteNode_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.DataContext is ProxyNodeViewModel node)
        {
            _nodes.Remove(node);
            txtNodeCount.Text = _nodes.Count > 0 ? $"({_nodes.Count} 个节点)" : "";
            if (_nodes.Count == 0)
            {
                btnPreview.IsEnabled = _groups.Count > 0;
                btnSave.IsEnabled = _groups.Count > 0;
            }
            UpdateStatus($"已删除节点: {node.Name}");
        }
    }

    private void MoveNodeUp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.DataContext is ProxyNodeViewModel node)
        {
            var index = _nodes.IndexOf(node);
            if (index > 0)
            {
                _nodes.Move(index, index - 1);
            }
        }
    }

    private void MoveNodeDown_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.DataContext is ProxyNodeViewModel node)
        {
            var index = _nodes.IndexOf(node);
            if (index >= 0 && index < _nodes.Count - 1)
            {
                _nodes.Move(index, index + 1);
            }
        }
    }


    #endregion

    #region Group Events

    private void AddGroup_Click(object sender, RoutedEventArgs e)
    {
        var groupName = $"Group{_groups.Count + 1}";
        var newGroup = new ProxyGroupViewModel { Name = groupName, Type = "select" };
        newGroup.Nodes.Add("DIRECT");
        _groups.Add(newGroup);
        _selectedGroup = newGroup;
        UpdateGroupCount();
        btnPreview.IsEnabled = true;
        btnSave.IsEnabled = true;
        UpdateStatus($"已添加分组: {groupName}");
    }

    private void SelectGroup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.DataContext is ProxyGroupViewModel group)
        {
            _selectedGroup = group;
            UpdateStatus($"已选中分组: {group.Name}");
        }
    }

    private void GroupName_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is TextBox textBox)
        {
            textBox.IsReadOnly = false;
            textBox.Focus();
            textBox.SelectAll();
            e.Handled = true;
        }
    }

    private void GroupName_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox textBox)
        {
            textBox.IsReadOnly = true;
        }
    }

    private void GroupName_KeyDown(object sender, KeyEventArgs e)
    {
        if (sender is TextBox textBox)
        {
            if (e.Key == Key.Enter || e.Key == Key.Escape)
            {
                textBox.IsReadOnly = true;
                e.Handled = true;
            }
        }
    }

    private void DeleteGroup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.DataContext is ProxyGroupViewModel group)
        {
            _groups.Remove(group);
            if (_selectedGroup == group)
            {
                _selectedGroup = _groups.FirstOrDefault();
            }
            UpdateGroupCount();
            if (_groups.Count == 0 && _nodes.Count == 0)
            {
                btnPreview.IsEnabled = false;
                btnSave.IsEnabled = false;
            }
            UpdateStatus($"已删除分组: {group.Name}");
        }
    }

    private void ToggleGroupExpand_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.DataContext is ProxyGroupViewModel group)
        {
            group.IsExpanded = !group.IsExpanded;
        }
    }

    private void ExpandAllGroups_Click(object sender, RoutedEventArgs e)
    {
        foreach (var group in _groups)
        {
            group.IsExpanded = true;
        }
        UpdateStatus("已展开全部分组");
    }

    private void CollapseAllGroups_Click(object sender, RoutedEventArgs e)
    {
        foreach (var group in _groups)
        {
            group.IsExpanded = false;
        }
        UpdateStatus("已收起全部分组");
    }

    private void RemoveNodeFromGroup_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button)
        {
            var nodeName = button.DataContext as string;
            var group = FindParentGroup(button);
            if (group != null && nodeName != null)
            {
                group.Nodes.Remove(nodeName);
                group.NotifyNodeCountChanged();
                UpdateStatus($"已从分组 {group.Name} 移除: {nodeName}");
            }
        }
    }

    private void MoveGroupNodeUp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button)
        {
            var nodeName = button.DataContext as string;
            var group = FindParentGroup(button);
            if (group != null && nodeName != null)
            {
                var index = group.Nodes.IndexOf(nodeName);
                if (index > 0)
                {
                    group.Nodes.Move(index, index - 1);
                }
            }
        }
    }

    private void MoveGroupNodeDown_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button)
        {
            var nodeName = button.DataContext as string;
            var group = FindParentGroup(button);
            if (group != null && nodeName != null)
            {
                var index = group.Nodes.IndexOf(nodeName);
                if (index >= 0 && index < group.Nodes.Count - 1)
                {
                    group.Nodes.Move(index, index + 1);
                }
            }
        }
    }

    private ProxyGroupViewModel? FindParentGroup(DependencyObject? element)
    {
        while (element != null)
        {
            if (element is FrameworkElement fe && fe.DataContext is ProxyGroupViewModel group)
            {
                return group;
            }
            element = VisualTreeHelper.GetParent(element);
        }
        return null;
    }

    #endregion

    private void UpdateStatus(string message, bool isError = false)
    {
        txtStatus.Text = message;
        txtStatus.Foreground = isError
            ? Brushes.IndianRed
            : new SolidColorBrush(Color.FromRgb(128, 128, 128));
    }
}

/// <summary>
/// 代理节点视图模型
/// </summary>
public class ProxyNodeViewModel : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private readonly ProxyNode _originalNode;

    public ProxyNodeViewModel(ProxyNode node)
    {
        _originalNode = node;
        _name = node.Name;
    }

    public string Name
    {
        get => _name;
        set
        {
            if (_name != value)
            {
                _name = value;
                OnPropertyChanged();
            }
        }
    }

    public string Type => _originalNode.Type.ToUpper();

    public string Server => _originalNode.Server;

    public int Port => _originalNode.Port;

    public ProxyNode ToProxyNode()
    {
        return new ProxyNode
        {
            Name = _name,
            Type = _originalNode.Type,
            Server = _originalNode.Server,
            Port = _originalNode.Port,
            Password = _originalNode.Password,
            Cipher = _originalNode.Cipher,
            Udp = _originalNode.Udp,
            Protocol = _originalNode.Protocol,
            ProtocolParam = _originalNode.ProtocolParam,
            Obfs = _originalNode.Obfs,
            ObfsParam = _originalNode.ObfsParam,
            Uuid = _originalNode.Uuid,
            AlterId = _originalNode.AlterId,
            Network = _originalNode.Network,
            Tls = _originalNode.Tls,
            Sni = _originalNode.Sni,
            WsOpts = _originalNode.WsOpts,
            SkipCertVerify = _originalNode.SkipCertVerify
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

/// <summary>
/// 代理分组视图模型
/// </summary>
public class ProxyGroupViewModel : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private string _type = "select";
    private bool _isExpanded = true;

    public ProxyGroupViewModel()
    {
        Nodes = new ObservableCollection<string>();
    }

    public string Name
    {
        get => _name;
        set
        {
            if (_name != value)
            {
                _name = value;
                OnPropertyChanged();
            }
        }
    }

    public string Type
    {
        get => _type;
        set
        {
            if (_type != value)
            {
                _type = value;
                OnPropertyChanged();
            }
        }
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded != value)
            {
                _isExpanded = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ExpandIcon));
            }
        }
    }

    public string ExpandIcon => _isExpanded ? "\uE70D" : "\uE70E";

    public ObservableCollection<string> Nodes { get; }

    public string NodeCountDisplay => $"{Nodes.Count} 个节点";

    public void NotifyNodeCountChanged()
    {
        OnPropertyChanged(nameof(NodeCountDisplay));
    }

    public ProxyGroupInfo ToGroupInfo()
    {
        return new ProxyGroupInfo
        {
            Name = _name,
            Type = _type,
            Nodes = Nodes.ToList()
        };
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}

/// <summary>
/// 协议类型到颜色的转换器
/// </summary>
public class TypeToColorConverter : IValueConverter
{
    public static readonly TypeToColorConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var type = value?.ToString()?.ToLower() ?? "";
        return type switch
        {
            "ss" => Color.FromRgb(76, 175, 80),
            "ssr" => Color.FromRgb(156, 39, 176),
            "vmess" => Color.FromRgb(33, 150, 243),
            "trojan" => Color.FromRgb(255, 152, 0),
            _ => Color.FromRgb(158, 158, 158)
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// 布尔值到可见性的转换器
/// </summary>
public class BoolToVisibilityConverter : IValueConverter
{
    public static readonly BoolToVisibilityConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        return value is true ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// 保存的配置
/// </summary>
public class SavedConfig
{
    public List<ProxyNode> Nodes { get; set; } = new();
    public List<ProxyGroupInfo> Groups { get; set; } = new();
}
