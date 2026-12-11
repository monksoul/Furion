# Furion.Samples.NodeSsrPlugin

这是 Furion 的 Node SSR 插件样例，用来演示前端构建产物作为插件静态资源装载。

## 构建与打包

- 构建：本样例没有 .NET 工程；先执行 `npm ci && npm run build` 生成前端产物。
- 打包：`pwsh backend/scripts/pack-sample-plugins.ps1 -Configuration Release`。
- 演练：仓库根执行 `pwsh backend/scripts/drill-node-ssr-sample.ps1`（见下）。
