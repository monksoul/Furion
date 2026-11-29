// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests.SignalRPlugin;

/// <summary>
/// SignalR 探针插件的入口类型
/// </summary>
/// <remarks>
/// 启动与停止都不做任何事，服务注册与 hub 映射放在同项目的模块里。
/// </remarks>
public sealed class SignalRPlugin : IFurionPlugin
{
    /// <inheritdoc />
    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
