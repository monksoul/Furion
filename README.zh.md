**中文** | [English](README.md)

# Furion

**面向 ASP.NET Core 的运行时插件微内核。**

Furion 为 ASP.NET Core 宿主提供一套插件系统，以公开契约、`.fpkg` 包格式和完整的生命周期管理为基础，使业务能力能够独立开发、交付与运维。

## 环境要求

.NET 11 SDK 与 ASP.NET Core 11。

## 安装

```bash
dotnet add package Furion --version 6.0.0
```

## 使用

```csharp
using Furion;

var builder = WebApplication.CreateBuilder(args);
builder.AddFurion();

var app = builder.Build();
app.UseFurion();
app.Run();
```

## 包组成

| 包 | 使用方 | 作用 |
| --- | --- | --- |
| `Furion` | 宿主 | 运行时、插件装载与生命周期管理 |
| `Furion.Abstractions` | 插件作者 | 接口、模型、选项、清单类型与错误码 |
| `Furion.Hosting` | 宿主扩展与管理类插件 | 管理、签名、生命周期与可观测契约 |

## 插件

Furion 支持运行时入口、静态前端、根前端与进程型四种插件。运行时入口插件的目标框架为 `net11.0`，引用 `Furion.Abstractions`；每类插件都使用 `furion-plugin.json` 清单，并以 `.fpkg` 文件分发。

使用 CLI 创建并运行一个插件：

```bash
dotnet tool install -g Furion.Tool --version 6.0.0
dotnet new install Furion.Plugin.Template::6.0.0
furion new Acme.Greeter
cd Acme.Greeter
dotnet run --project Acme.Greeter.DevHost -- --urls http://127.0.0.1:5189
```

请求 `http://127.0.0.1:5189/furion/acme-greeter/Plugin/hello`，响应为 `hello from acme-greeter`。

## 文档

- [文档](https://next.furion.net/docs)
- [快速开始](https://next.furion.net/docs/getting-started/quickstart)
- [架构](https://next.furion.net/docs/core/architecture)
- [CLI 命令参考](https://next.furion.net/docs/reference/cli)
- [版本动态](https://next.furion.net/changelog)

## 贡献

源码托管于 [Gitee](https://gitee.com/dotnetchina/Furion)。问题反馈与功能建议可通过 [Gitee Issues](https://gitee.com/dotnetchina/Furion/issues) 提交；欢迎 Pull Request，改动应保持聚焦并包含相关测试。

## 许可证

Furion 使用 [Mozilla Public License 2.0](LICENSE) 许可。
