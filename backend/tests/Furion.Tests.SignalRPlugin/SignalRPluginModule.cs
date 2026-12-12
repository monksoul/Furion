// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using System.Net.WebSockets;

namespace Furion.Tests.SignalRPlugin;

/// <summary>
/// 注册探针插件服务并映射 hub
/// </summary>
/// <remarks>
/// hub 是服务端处理客户端连接的组件。
/// 按请求作用域服务每次请求新建，推送服务和后台推送任务全局共用一个。
/// 四个 hub 分别映射到 <c>/chat</c>、<c>/secure</c>、<c>/permission</c>、<c>/options</c>。
/// </remarks>
public sealed class SignalRPluginModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddScoped<ISignalRPluginScopedService, SignalRPluginScopedService>();

        if (string.Equals(context.PluginEnvironment?.PluginId, "signalr-plugin", StringComparison.Ordinal))
        {
            context.Services.AddSingleton<IFurionAuthenticationGate, SignalRSpikeGate>();
        }

        context.Services.AddSingleton<SignalRPushService>();
        context.Services.AddHostedService<SignalRBackgroundPusher>();
        context.Services.AddSignalR().AddMessagePackProtocol();
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.UseWebSockets();
        context.App.MapGet("/ws", EchoWebSocketAsync);
        context.App.MapHub<SpikeHub>("/chat");
        context.App.MapHub<SecureHub>("/secure");
        context.App.MapHub<PermissionHub>("/permission");
        context.App.MapHub<OptionsHub>("/options");
    }

    /// <summary>
    /// 回显 WebSocket 消息
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>处理任务</returns>
    private static async Task EchoWebSocketAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        var buffer = new byte[4096];
        while (socket.State is WebSocketState.Open)
        {
            var result = await socket.ReceiveAsync(buffer, context.RequestAborted);
            if (result.MessageType is WebSocketMessageType.Close)
            {
                await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, context.RequestAborted);
                return;
            }

            await socket.SendAsync(buffer.AsMemory(0, result.Count), result.MessageType, result.EndOfMessage, context.RequestAborted);
        }
    }
}
