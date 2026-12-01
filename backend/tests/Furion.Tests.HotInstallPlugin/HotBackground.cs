// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests.HotInstallPlugin;

/// <summary>
/// 插件激活时启动的后台服务
/// </summary>
/// <remarks>
/// 启动后把静态标记 <c>Ran</c> 置为真，停止时复位。
/// 测试读这个标记判断激活有没有带起后台服务。
/// </remarks>
public sealed class HotBackground : IHostedService
{
    /// <summary>
    /// 后台服务是否已启动
    /// </summary>
    public static bool Ran { get; private set; }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        Ran = true;
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken)
    {
        Ran = false;
        return Task.CompletedTask;
    }
}
