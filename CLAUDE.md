# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## 项目概述

SubscriptionConverter 是一个 WPF 桌面应用程序，用于将代理订阅链接转换为 Clash 配置文件。支持 SS、SSR、VMess、Trojan 四种代理协议的解析和转换。

## 构建命令

```bash
# 构建项目
dotnet build SubscriptionConverter/SubscriptionConverter.csproj

# 发布单文件可执行程序
dotnet publish SubscriptionConverter/SubscriptionConverter.csproj -c Release -r win-x64 --self-contained
```

## 技术栈

- .NET 8.0 WPF 应用程序
- YamlDotNet 用于 YAML 序列化/反序列化
- 无单元测试框架

## 代码架构

### 核心服务层

- **SubscriptionParser** (`Services/SubscriptionParser.cs`): 解析代理订阅链接
  - 支持四种协议: ss://、ssr://、vmess://、trojan://
  - 处理 Base64 编码和 URL 安全的 Base64 变体
  - 自动处理重名节点

- **ClashConfigGenerator** (`Services/ClashConfigGenerator.cs`): 生成 Clash 配置
  - `GenerateConfig()`: 将节点列表转换为 YAML 配置
  - `ParseConfig()`: 从 YAML 反向解析节点和分组
  - 内置默认规则集

### 数据模型

- **ProxyNode** (`Models/ProxyNode.cs`): 代理节点数据模型，包含各协议特有字段
- **ProxyGroupInfo** (`Models/ProxyGroupInfo.cs`): 代理分组信息

### UI 层

- **MainWindow**: 主界面，包含节点列表、分组管理、拖放导入
- **PreviewWindow**: YAML 预览和编辑窗口
- ViewModel 类定义在 MainWindow.xaml.cs 中: `ProxyNodeViewModel`、`ProxyGroupViewModel`

### 数据流

1. 用户输入订阅链接或拖入配置文件
2. SubscriptionParser 解析为 ProxyNode 列表
3. 用户通过 UI 管理节点和分组
4. ClashConfigGenerator 生成最终 YAML 配置

## 关键实现细节

- 节点名称变更时会同步更新所有分组中的引用
- 支持从 URL 下载配置或导入本地 YAML 文件
- 配置可保存为 JSON 到 config/config.json
