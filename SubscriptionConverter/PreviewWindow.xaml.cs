using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace SubscriptionConverter;

public partial class PreviewWindow : Window
{
    private readonly string _originalContent;
    private bool _isModified;

    public string? ModifiedContent { get; private set; }
    public bool Applied { get; private set; }

    public PreviewWindow(string content)
    {
        InitializeComponent();
        _originalContent = content;
        txtContent.Text = content;
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            if (WindowState == WindowState.Maximized)
                WindowState = WindowState.Normal;
            else
                WindowState = WindowState.Maximized;
        }
        else
        {
            DragMove();
        }
    }

    private void TxtContent_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        _isModified = txtContent.Text != _originalContent;
        btnApply.IsEnabled = _isModified;

        if (_isModified)
        {
            txtStatus.Text = "配置已修改，点击\"应用修改\"更新到主界面";
            txtStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 193, 7));
        }
        else
        {
            txtStatus.Text = "可直接编辑配置内容";
            txtStatus.Foreground = new SolidColorBrush(Color.FromRgb(128, 128, 128));
        }
    }

    private void BtnApply_Click(object sender, RoutedEventArgs e)
    {
        ModifiedContent = txtContent.Text;
        Applied = true;
        DialogResult = true;
        Close();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isModified)
        {
            var result = MessageBox.Show(
                "配置已修改，是否放弃修改？",
                "确认",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.No)
            {
                return;
            }
        }

        DialogResult = false;
        Close();
    }
}
