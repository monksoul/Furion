// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests.HotInstallPlugin;

/// <summary>
/// 热安装演示插件入口
/// </summary>
/// <remarks>
/// 入口只负责生命周期，服务、中间件、端点都由模块装配。
/// </remarks>
public sealed class HotDemoPlugin : IFurionPlugin
{
    /// <inheritdoc />
    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
