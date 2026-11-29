// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Hosting;

namespace Furion.Tests.SignalRPlugin;

/// <summary>
/// 在后台把插件推送队列里的消息发给客户端
/// </summary>
/// <remarks>
/// 消息来自插件的后台推送队列。
/// 发送不在 hub 调用栈里执行，hub 是服务端处理客户端连接的组件。
/// 宿主停止时读取循环随停止令牌结束。
/// </remarks>
/// <param name="service">插件推送服务</param>
public sealed class SignalRBackgroundPusher(SignalRPushService service) : BackgroundService
{
    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in service.ReadBackgroundAsync(stoppingToken).ConfigureAwait(false))
        {
            await service.PushAllAsync(message).ConfigureAwait(false);
        }
    }
}
