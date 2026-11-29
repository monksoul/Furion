# Furion.Plugin1

这是一个 Furion **进程型插件工程**（`shape: "process"`）：一个独立程序，由宿主拉起、反代、停止，与宿主进程硬隔离。

## 目录结构

| 路径 | 作用 |
| --- | --- |
| `Furion.Plugin1` | 进程本体：一个最小的 ASP.NET Core 程序，监听大脑注入的 `MAIN_PORT` |
| `Furion.Plugin1.sln` / `Furion.Plugin1.slnx` | 解决方案，两者工程集合一致 |

## 必须遵守的进程契约

大脑启动本进程时注入端口与令牌，并按下表访问固定端点：

| 端点 | 方法 | 用途 |
| --- | --- | --- |
| `/furion-healthz` | GET | 就绪探针。配置了挑战头时必须回显 HMAC，见 `Program.cs` |
| `/furion-shutdown` | POST | 优雅停止。必须校验 `FURION_PLUGIN_TOKEN_HEADER` 里的令牌 |

业务端点直接写在 `Program.cs`，宿主会按清单的 `mountAt` 反代到：

- `plugin`（默认）：`/furion/{插件标识}/...`
- `root`：宿主根地址
- `admin`：管理控制台地址
- `fixed`：固定 `<RoutePrefix>/-/{插件标识}`

## 打包

```powershell
dotnet build Furion.Plugin1.slnx -c Release
furion pack -s Furion.Plugin1/bin/Release/net11.0 -o Furion.Plugin1.fpkg
```

`-s` 指向编译输出目录，根层要有 `furion-plugin.json`（清单随构建复制到输出目录）。

## 说明

- 进程型插件不声明 `entry`、`endpoints` 或 `frontend`，也不参与宿主进程内服务注册与解析。
- 清单的 `process` 段决定启动命令、端口变量与超时；改这些字段不用改宿主代码。
- 需要签名时加 `--key-file <作者私钥.pem> --signer "<署名>"`。
