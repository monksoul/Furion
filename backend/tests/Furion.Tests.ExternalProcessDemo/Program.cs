// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

// 进程型插件验收载体，独立 ASP.NET Core 应用由子进程启动
// 端口取宿主注入的 MAIN_PORT 环境变量，健康与停止端点遵循进程型插件约定

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

[assembly: ExcludeFromCodeCoverage]

var sleep = args.Contains("--sleep");
var spew = args.Contains("--spew");
var hugeLine = args.Contains("--huge-line");
var slowHook = args.Contains("--slow-hook");
var hangHook = args.Contains("--hang-hook");
var earlyStatus = args.Contains("--early-status");
var slowRoot = args.Contains("--slow-root");
var streamRoot = args.Contains("--stream-root");
var utf8Output = args.Contains("--utf8-output");
var exitAfterIndex = Array.IndexOf(args, "--exit-after");
var exitAfterMilliseconds = exitAfterIndex >= 0 && exitAfterIndex + 1 < args.Length && int.TryParse(args[exitAfterIndex + 1], out var parsed) ? parsed : 0;

if (sleep)
{
    await Task.Delay(Timeout.InfiniteTimeSpan);
    return;
}

var port = Environment.GetEnvironmentVariable("MAIN_PORT") ?? "0";
var builder = WebApplication.CreateBuilder([]);
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
var app = builder.Build();

var channelToken = Environment.GetEnvironmentVariable("FURION_PLUGIN_TOKEN");
var channelTokenHeader = Environment.GetEnvironmentVariable("FURION_PLUGIN_TOKEN_HEADER");
if (!string.IsNullOrEmpty(channelToken) && !string.IsNullOrEmpty(channelTokenHeader))
{
    app.Use(async (context, next) =>
    {
        var healthProbe = context.Request.Path.Value?.Contains("furion-healthz", StringComparison.Ordinal) == true;
        if (!healthProbe
            && (!context.Request.Headers.TryGetValue(channelTokenHeader, out var provided)
                || !string.Equals(provided.ToString(), channelToken, StringComparison.Ordinal)))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        await next();
    });
}

app.MapGet("/", async () =>
{
    if (slowRoot)
    {
        await Task.Delay(5000); // furion-wait-discipline-ignore: 外部进程演示载荷故意等待 | 为何有界: 固定 5 秒后继续，演示进程由测试限时终止
    }

    if (streamRoot)
    {
        return Results.Stream(async stream =>
        {
            for (var i = 0; i < 10; i++)
            {
                await stream.WriteAsync("chunk;"u8.ToArray());
                await stream.FlushAsync();
                await Task.Delay(500);
            }
        });
    }

    return Results.Text($"demo:{Environment.GetEnvironmentVariable("FURION_PLUGIN_ID") ?? "?"}:{Environment.GetEnvironmentVariable("MAIN_PORT") ?? "?"}:{Environment.GetEnvironmentVariable("MY_PORT") ?? "?"}");
});
app.MapGet("/file", () => Results.Bytes("file-body"u8.ToArray(), "application/octet-stream"));
app.MapGet("/large", () =>
{
    var payload = new byte[256 * 1024];
    for (var index = 0; index < payload.Length; index++)
    {
        payload[index] = (byte)(index % 251);
    }

    return Results.Bytes(payload, "application/octet-stream");
});
app.MapGet("/redirect", () => Results.Redirect(Environment.GetEnvironmentVariable("REDIRECT_TARGET") ?? "https://example.invalid/steal"));
app.MapGet("/stall", () => Results.Stream(async stream =>
{
    await stream.WriteAsync("first;"u8.ToArray());
    await stream.FlushAsync();
    await Task.Delay(5000); // furion-wait-discipline-ignore: 外部进程演示载荷故意等待 | 为何有界: 固定 5 秒后继续，演示进程由测试限时终止
}));
// 健康回执必须用通道令牌对本次挑战计算 HMAC，端口上的占位进程答不出这个回执
app.MapGet("/furion/-/{id}/{**path}", (string id, string? path) => Results.Text($"fixed:{path ?? string.Empty}"));
app.MapGet("/furion/prefix/{**path}", (string? path) => Results.Text($"preserved:{path ?? string.Empty}"));
app.MapGet("/furion/{**path}", (string? path) => Results.Text($"admin:{path ?? string.Empty}"));
IResult Health(HttpRequest request, HttpResponse response)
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

    return Results.Text(earlyStatus ? "early" : "ok", statusCode: earlyStatus ? StatusCodes.Status102Processing : null);
}

app.MapGet("/furion-healthz", Health);
app.MapGet("/furion/-/{id}/furion-healthz", Health);
app.MapGet("/furion/furion-healthz", Health);
app.MapGet("/furion/prefix/furion-healthz", Health);
app.MapGet("/furion/{id}/furion-healthz", Health);

var receivedEvents = new ConcurrentQueue<(string Event, JsonElement Data, string OccurredAtUtc)>();
app.MapGet("/furion-healthz-noecho", () => Results.Text("ok"));
app.MapPost("/furion-events", async (HttpRequest request) =>
{
    using var reader = new StreamReader(request.Body);
    var body = await reader.ReadToEndAsync();
    using var document = JsonDocument.Parse(body);
    var root = document.RootElement;
    receivedEvents.Enqueue((root.GetProperty("event").GetString() ?? "?", root.GetProperty("data").Clone(), root.GetProperty("occurredAtUtc").GetString() ?? "?"));
    return Results.Ok();
});
app.MapGet("/furion-events", () => Results.Json(receivedEvents.Select(item => new { item.Event, item.Data, item.OccurredAtUtc }).ToArray()));
app.MapPost("/furion-shutdown", async () =>
{
    if (hangHook)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan);
    }

    _ = Task.Run(async () =>
    {
        await Task.Delay(slowHook ? 5000 : 100);
        await app.StopAsync();
    });
    return Results.Accepted();
});

if (utf8Output)
{
    var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    using var stdout = Console.OpenStandardOutput();
    var lines = new[]
    {
        new string('汉', 5000) + "😀尾页",
        new string('汉', 20000)
    };
    foreach (var line in lines)
    {
        var bytes = encoding.GetBytes(line + "\n");
        stdout.Write(bytes, 0, bytes.Length);
    }

    stdout.Flush();
}

if (hugeLine)
{
    Console.WriteLine(new string('x', 2 * 1024 * 1024));
    Console.WriteLine("huge-line-done");
}

if (spew)
{
    _ = Task.Run(async () =>
    {
        var line = new string('x', 200);
        while (true) // furion-wait-discipline-ignore: 外部进程演示载荷常驻 | 为何有界: 由测试发停止信号或进程终止，不自行退出
        {
            Console.WriteLine(line);
            await Task.Delay(10); // furion-wait-discipline-ignore: 外部进程演示轮询间隔 | 为何有界: 10 毫秒退避，循环由停止信号终止
        }
    });
}

if (exitAfterMilliseconds > 0)
{
    _ = Task.Run(async () =>
    {
        await Task.Delay(exitAfterMilliseconds);
        Environment.Exit(7);
    });
}

await app.RunAsync();
