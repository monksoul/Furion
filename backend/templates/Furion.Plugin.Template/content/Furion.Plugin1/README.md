# Furion.Plugin1

这是一个 Furion **插件工程**：可以被宿主安装、启用、禁用、卸载的可热插拔模块，不是能独立运行的应用。安装即生效，卸载后默认清理干净。

## 模板参数

生成时用 `dotnet new furion-plugin` 的参数选形态与元数据：

| 参数 | 取值 | 说明 |
| --- | --- | --- |
| `--Shape` | `in-process`（默认）/ `process` / `frontend` / `root-frontend` | 插件形态。进程内入口、独立进程、纯前端、根前端 |
| `--Views`、`-V` | `None`（默认）/ `Razor` / `Root` / `Admin` | 仅在 `in-process` 形态下生效：是否带 Razor 视图与静态资源，以及挂载槽 |
| `--PluginId` | 小写 kebab 标识 | 留空时由项目名派生，写进清单 `id` 与路由前缀 |
| `--Author` | 字符串 | 写进清单 `author` 与 `LICENSE` 版权行 |
| `--Company` | 字符串 | 写进清单 `company` 与 `LICENSE` 版权行 |
| `--License` | SPDX 标识 | 写进清单 `license`；模板自带 `LICENSE` 是 MIT 全文，选其他许可证时请同步替换全文 |

> **`--Author` 与 `--Company` 默认为空**：生成后会写空到清单与 `LICENSE` 版权行，打包器不强制但发布前必须显式传入真实作者与主体，禁止沿用模板作者身份。`--License` 默认 MIT 只是模板自带全文的许可标识，换成其他许可证时同步替换 `LICENSE` 全文。

四种形态各生成一次：

```powershell
dotnet new furion-plugin -n Acme.Plain
dotnet new furion-plugin -n Acme.Proc -Shape process
dotnet new furion-plugin -n Acme.Ui -Shape frontend
dotnet new furion-plugin -n Acme.Site -Shape root-frontend
```

本工程是 `in-process` 形态，目录结构如下。

## 目录结构

| 目录 | 作用 |
| --- | --- |
| `Furion.Plugin1` | 插件本体：入口、控制器、视图与静态资源 |
| `Furion.Plugin1.Contracts` | 插件契约：给其他插件或宿主引用的接口 |
| `Furion.Plugin1.DevHost` | 开发宿主：本地启动并加载插件，用来调试 |
| `Furion.Plugin1.Tests` | 单元测试 |

## 本地调试

1. 把 `Furion.Plugin1.DevHost` 设为启动项目，按 F5 运行。它的 `Properties/launchSettings.json` 已经配好两件事：`ASPNETCORE_ENVIRONMENT=Development`（只有开发环境才直载插件输出目录）与 `FURION_DEVELOPER_PLUGINS=../Furion.Plugin1/bin/Debug/net11.0`（指向插件编译输出目录）。
2. 浏览器访问插件端点。DevHost 的 `applicationUrl` 是 `http://127.0.0.1:0`，端口由运行时分配，启动后从控制台 `Now listening on:` 一行读取实际端口；需要固定端口时把 `launchSettings.json` 两个 profile 的 `applicationUrl` 改成固定地址，或用 `dotnet run --project Furion.Plugin1.DevHost -- --urls http://127.0.0.1:5189` 覆盖：
   - 默认形态（普通插件）：`http://127.0.0.1:<port>/furion/plugin1/Plugin/hello`
   - Razor 形态（`-V Razor`）：另有页面 `http://127.0.0.1:<port>/furion/plugin1/Home/Index` 与静态首页 `http://127.0.0.1:<port>/furion/plugin1/`
3. 在插件代码里打断点即可命中，包括跨插件加载的代码。

> `5120` 是样例宿主 `Furion.Samples.Host` 的端口，不是 DevHost；DevHost 不固定端口，两者不会互相占用。DevHost 只做 F5 直载调试，没有安装沙箱与身份插件，因此**不提供** `/furion/plugins` 管理面；也不要对它执行 `furion install`。

## 打包

在解决方案根执行。目录里同时有 `Furion.Plugin1.sln` 与 `Furion.Plugin1.slnx`，两者工程集合一致；命令行显式指定其中一个，不要裸跑 `dotnet build`（同目录有多个解决方案文件时 MSBuild 无法判断用哪一个）。

```powershell
dotnet build Furion.Plugin1.slnx -c Release
furion pack -s Furion.Plugin1/bin/Release/net11.0 -o Furion.Plugin1.fpkg
```

- 老版本 Visual Studio 只认 `.sln`，可用 `dotnet build Furion.Plugin1.sln -c Release`，产物路径相同。
- `-s` 指向插件工程的编译输出目录，根层要有 `furion-plugin.json`。
- 需要签名时加 `--key-file <作者私钥.pem> --signer "<署名>"`。

## 安装与卸载

`.fpkg` 要装进一个**运行中的宿主**。管理面由官方管理控制台插件 `furion-sandbox` 提供、登录由 `furion-identity` 提供（装法见仓库文档的快速上手 §4.5），CLI 安装还要带上登录拿到的令牌：

```powershell
$env:FURION_TOKEN = '<登录管理面拿到的令牌>'

furion install Furion.Plugin1.fpkg --http http://127.0.0.1:5120/furion
furion uninstall plugin1 --http http://127.0.0.1:5120/furion
```

- `--http` 要带管理面挂载前缀（样例宿主是 `/furion`）。
- 令牌只放环境变量 `FURION_TOKEN`，不要用 `--token` 传，否则会出现在进程列表与命令历史里。
- 卸载位置参数是**插件标识**（清单 `id`），本模板默认 `plugin1`；改名生成后以清单为准。

更多说明见 Furion 文档的快速开始与插件开发指南。
