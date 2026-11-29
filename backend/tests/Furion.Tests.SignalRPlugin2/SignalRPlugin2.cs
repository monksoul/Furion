// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests.SignalRPlugin2;

/// <summary>
/// 验证同名 hub 隔离的探针插件入口
/// </summary>
/// <remarks>
/// 本插件的 hub 类型名和路由与第一个探针插件相同。
/// 启动与停止都不做任何事，注册动作放在同项目的模块里。
/// </remarks>
public sealed class SignalRPlugin2 : IFurionPlugin
{
    /// <inheritdoc />
    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
