// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Cryptography;
using System.Text;

var port = Environment.GetEnvironmentVariable("MAIN_PORT") ?? "0";
var builder = WebApplication.CreateBuilder([]);
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
var app = builder.Build();

app.MapGet("/", () => Results.Text("hello from external process sample"));

app.MapGet("/furion-healthz", (HttpRequest request, HttpResponse response) =>
{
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
