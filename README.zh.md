**中文** | [English](README.md)

# Furion

**一切皆插件，安装即有效，卸载零残留。**

Furion 是面向 .NET 11 与 ASP.NET Core 11 的运行时插件微内核。业务能力以独立插件交付，并在运行时完成全生命周期管理。

## 为什么是 Furion

写代码越来越快，交付却依然很重。功能完成之后，真正困难的是：怎样把它装进一个正在运行的系统，怎样随时换掉，又怎样在移除之后恢复干净。

Furion 把插件当作运行时的一等公民，在 ASP.NET Core 之上补齐生命周期这一层。

- **一切皆插件**：每一项能力都以独立 `.fpkg` 插件交付，可按客户、版本或场景自由组合。
- **热插拔**：安装、启用、停用、重载、升级与卸载，全程在运行中的宿主内完成。
- **自动发现**：插件放入约定来源或通过分发通道安装后即被识别，无需手工登记。
- **安装即有效**：激活插件即可调用其接口与页面，无需为每个功能重新发布宿主。
- **卸载零残留**：端点、服务、事件订阅、静态资源与装载上下文随插件一并撤销，宿主回归干净状态。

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

## 交付形态

Furion 支持四种插件形态，各自具有不同的运行边界：

| 形态 | 运行方式 |
| --- | --- |
| 运行时入口型（`inProcess`） | 在宿主进程内运行，拥有独立的依赖与生命周期。支持控制器、最小 API、Razor 页面、SignalR Hub 与后台服务。 |
| 纯前端型（`frontend`） | 在插件前缀下托管静态站点或 SPA。 |
| 根前端型（`mountAt: "root"`） | 将站点挂载到宿主根地址。同一时刻只允许一个活跃的根槽占位。 |
| 进程型（`process`） | 作为独立子进程运行，经 HTTP 反向代理接入，适用于其他运行时或进程级故障边界。 |

## 快速开始

运行时入口插件的目标框架为 `net11.0`，引用 `Furion.Abstractions`。每类插件都使用 `furion-plugin.json` 清单，并以 `.fpkg` 文件分发。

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
