# Furion.Plugin1

这是一个 Furion **根前端插件工程**（`shape: "frontend"` + `mountAt: "root"`）：只有静态构建产物，挂载在宿主根地址，装一个包即部署一整个网站。

## 目录结构

| 路径 | 作用 |
| --- | --- |
| `furion-plugin.json` | 插件清单：`shape: "frontend"` + `mountAt: "root"` + `frontend` 段 |
| `wwwroot` | 前端产物目录，入口是 `wwwroot/index.html` |

## 开发

把前端框架的构建输出指向 `wwwroot`。本工程没有编译步骤，改完静态文件直接打包即可。

## 打包

在清单所在目录执行：

```powershell
furion pack -s . -o Furion.Plugin1.fpkg
```

## 说明

- 根槽全局至多一个活跃占位：占用期再装第二个根前端包会被 `plugin.root_mount_occupied` 拒绝。
- 卸载或禁用本插件即释放根槽，其他根前端包才能进来。
- 根前端型不声明 `entry`、`endpoints` 与 `mountAt` 之外的挂载字段；声明了会被装包校验拒绝。
- 需要签名时加 `--key-file <作者私钥.pem> --signer "<署名>"`。
