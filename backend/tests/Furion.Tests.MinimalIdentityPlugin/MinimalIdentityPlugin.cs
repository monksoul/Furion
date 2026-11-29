// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests.MinimalIdentityPlugin;

/// <summary>
/// 最小身份插件入口
/// </summary>
/// <remarks>
/// 只实现身份接口，用来验证替换身份实现时宿主与管理台零改动。
/// </remarks>
public sealed class MinimalIdentityPlugin : IFurionPlugin
{
    /// <inheritdoc />
    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc />
    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
