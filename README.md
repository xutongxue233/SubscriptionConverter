# SubscriptionConverter

代理订阅转换工具 - 将 SS/SSR/VMess/Trojan 订阅链接转换为 Clash 配置文件。

## 功能特性

- 支持多种代理协议解析: SS、SSR、VMess、Trojan
- 支持从 URL 下载订阅或导入本地配置文件
- 支持拖放导入配置
- 可视化节点和分组管理
- 实时预览和编辑生成的 YAML 配置
- 内置常用分流规则

## 系统要求

- Windows 10/11
- .NET 8.0 Runtime

## 使用方法

1. 输入订阅链接或拖入配置文件
2. 点击"解析"按钮解析节点
3. 管理节点和分组
4. 预览或保存 Clash 配置

## 构建

```bash
# 构建
dotnet build SubscriptionConverter/SubscriptionConverter.csproj

# 发布
dotnet publish SubscriptionConverter/SubscriptionConverter.csproj -c Release -r win-x64 --self-contained
```

## 技术栈

- .NET 8.0 WPF
- YamlDotNet

## 许可证

MIT License
