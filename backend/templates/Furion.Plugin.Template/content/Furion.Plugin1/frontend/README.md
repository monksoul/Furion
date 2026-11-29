# Furion.Plugin1

这是一个 Furion **纯前端插件工程**（`shape: "frontend"`）：只有静态构建产物，没有 .NET 程序集，安装即激活。

## 目录结构

| 路径 | 作用 |
| --- | --- |
| `furion-plugin.json` | 插件清单：`shape: "frontend"` + `frontend` 段，安装期按它挂载静态资源 |
| `wwwroot` | 前端产物目录，入口是 `wwwroot/index.html` |

## 开发

把前端框架的构建输出指向 `wwwroot`。本工程没有编译步骤，改完静态文件直接打包即可。

## 打包

在清单所在目录执行：

```powershell
furion pack -s . -o Furion.Plugin1.fpkg
```

`-s` 指向直接包含 `furion-plugin.json` 的目录；`wwwroot` 会整体进入包内。

## 说明

- 纯前端插件不声明 `entry` 与 `endpoints`，声明了会被装包校验拒绝。
- 默认挂载在 `/furion/{插件标识}` 之下，随宿主 `Furion:RoutePrefix` 移动。
- 需要签名时加 `--key-file <作者私钥.pem> --signer "<署名>"`。
