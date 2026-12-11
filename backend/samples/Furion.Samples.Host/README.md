# Furion.Samples.Host

这是 Furion 的宿主样例，用来演示宿主启动、插件装载与管理控制台。

## 构建与运行

- 构建：`dotnet build Furion.Samples.Host.csproj -c Release`。
- 运行：`dotnet run --project Furion.Samples.Host.csproj -c Release`。
- 打包示例插件：`pwsh backend/scripts/pack-sample-plugins.ps1 -Configuration Release`。
