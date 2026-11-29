// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

// 进程型插件：一个独立程序，大脑拉起它并把公开路径反代过来。
// 大脑通过环境变量注入 MAIN_PORT，健康与停止端点必须按约定实现：
//   GET  /furion-healthz    就绪探针，返回 200
//   POST /furion-shutdown   优雅停止，凭 FURION_PLUGIN_TOKEN 校验
// 业务端点写在下面，随进程一起存活；插件不参与宿主进程内服务注册与解析。

using System.Security.Cryptography;
using System.Text;

var port = Environment.GetEnvironmentVariable("MAIN_PORT") ?? "0";
var builder = WebApplication.CreateBuilder([]);
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
var app = builder.Build();

app.MapGet("/", () => Results.Text("hello from Furion.Plugin1"));

app.MapGet("/furion-healthz", (HttpRequest request, HttpResponse response) =>
{
    // 大脑可能要求健康探针回显挑战值，其他进程无法冒充插件端口
    var challengeHeader = Environment.GetEnvironmentVariable("FURION_PLUGIN_CHALLENGE_HEADER");
    var responseHeader = Environment.GetEnvironmentVariable("FURION_PLUGIN_CHALLENGE_RESPONSE_HEADER");
    var token = Environment.GetEnvironmentVariable("FURION_PLUGIN_TOKEN");
    if (!string.IsNullOrWhiteSpace(challengeHeader)
        && !string.IsNullOrWhiteSpace(responseHeader)
        && !string.IsNullOrWhiteSpace(token)
        && request.Headers.TryGetValue(challengeHeader, out var challenge)
        && challenge.Count > 0)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(token));
        response.Headers[responseHeader] = Convert.ToBase64String(hmac.ComputeHash(Encoding.UTF8.GetBytes(challenge[0]!)));
    }

    return Results.Text("ok");
});

app.MapPost("/furion-shutdown", (HttpRequest request, IHostApplicationLifetime lifetime) =>
{
    // 停止端点必须校验大脑注入的令牌，否则同机进程可以让你下线
    var tokenHeader = Environment.GetEnvironmentVariable("FURION_PLUGIN_TOKEN_HEADER");
    var token = Environment.GetEnvironmentVariable("FURION_PLUGIN_TOKEN");
    if (string.IsNullOrWhiteSpace(tokenHeader)
        || string.IsNullOrWhiteSpace(token)
        || !request.Headers.TryGetValue(tokenHeader, out var provided)
        || !string.Equals(provided.ToString(), token, StringComparison.Ordinal))
    {
        return Results.Unauthorized();
    }

    _ = Task.Run(async () =>
    {
        await Task.Delay(50);
        lifetime.StopApplication();
    });
    return Results.Accepted();
});

await app.RunAsync();
