# Furion.Samples.OpenApi

这是 Furion 的 OpenAPI 样例插件，用来演示插件端点与 OpenAPI 文档。

## 构建与打包

- 构建：`dotnet build Furion.Samples.OpenApi.csproj -c Release`。
- 打包：`pwsh backend/scripts/pack-sample-plugins.ps1 -Configuration Release`。
- 测试：仓库根执行 `pwsh backend/scripts/ci-test.ps1 -Configuration Release`。
