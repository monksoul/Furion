// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests.ViewsPlugin2;

/// <summary>
/// 用来检查视图隔离的第二个插件入口
/// </summary>
/// <remarks>
/// 启动与停止都不做任何事，控制器与视图随插件装载。
/// 视图名和路径与第一个视图插件相同。
/// </remarks>
public sealed class ViewsPlugin2 : IFurionPlugin
{
    /// <inheritdoc />
    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
