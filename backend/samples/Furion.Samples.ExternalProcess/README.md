# Furion.Samples.ExternalProcess

这是 Furion 的样例插件工程，用来演示插件清单、入口与打包流程。

进程型插件是独立根应用，示例演示在插件进程内使用原生 JWT 与 Cookie 认证：

- `GET /jwt-demo-token` 用开发密钥签发 JWT；
- `GET /secure/jwt` 要求 `SampleJwt` 方案；
- `GET /cookie-login`、`GET /secure/cookie`、`GET /cookie-logout` 演示 Cookie 会话。

开发密钥可用环境变量 `FURION_SAMPLE_JWT_KEY` 覆盖；示例的登录端点不校验口令，只用于本地演示，不能用于生产。

## 构建与测试

- 构建：`dotnet build Furion.Samples.ExternalProcess.csproj -c Release`。
- 打包：`pwsh backend/scripts/pack-sample-plugins.ps1 -Configuration Release`。
- 测试：仓库根执行 `pwsh backend/scripts/ci-test.ps1 -Configuration Release`。
