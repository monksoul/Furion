// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests.FaultInjection.UninstallException;

/// <summary>
/// 卸载异常插件
/// </summary>
/// <remarks>
/// 停止时始终抛异常，用来验证卸载时捕获异常后继续清理。
/// 卸载要必须不留残留，也不能让插件异常拖死宿主。
/// </remarks>
public sealed class UninstallExceptionPlugin : IFurionPlugin
{
    /// <inheritdoc />
    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("Fault injection: plugin throws during stop.");
}
