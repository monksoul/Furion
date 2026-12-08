# Furion.Samples.ExternalProcess

这是 Furion 的样例插件工程，用来演示插件清单、入口与打包流程。

## 构建与测试

- 构建：`dotnet build Furion.Samples.ExternalProcess.csproj -c Release`。
- 打包：`pwsh backend/scripts/pack-sample-plugins.ps1 -Configuration Release`。
- 测试：仓库根执行 `pwsh backend/scripts/ci-test.ps1 -Configuration Release`。
