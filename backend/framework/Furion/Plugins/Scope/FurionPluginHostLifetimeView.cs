// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Scope;

/// <summary>
/// 插件可见的宿主生命周期只读视图
/// </summary>
/// <remarks>
/// 调用 <see cref="IHostApplicationLifetime.StopApplication" /> 会被拒绝并记一条安全审计。
/// </remarks>
/// <param name="inner">宿主生命周期</param>
/// <param name="pluginId">发起方插件标识</param>
/// <exception cref="ArgumentNullException">宿主生命周期或插件标识为空时抛出</exception>
internal sealed class FurionPluginHostLifetimeView(IHostApplicationLifetime inner, string pluginId) : IHostApplicationLifetime
{
    /// <summary>
    /// 宿主生命周期
    /// </summary>
    private readonly IHostApplicationLifetime _inner = inner ?? throw new ArgumentNullException(nameof(inner));

    /// <summary>
    /// 发起方插件标识
    /// </summary>
    private readonly string _pluginId = pluginId ?? throw new ArgumentNullException(nameof(pluginId));

    /// <inheritdoc />
    public CancellationToken ApplicationStarted => _inner.ApplicationStarted;

    /// <inheritdoc />
    public CancellationToken ApplicationStopping => _inner.ApplicationStopping;

    /// <inheritdoc />
    public CancellationToken ApplicationStopped => _inner.ApplicationStopped;

    /// <summary>
    /// 拒绝插件停止宿主
    /// </summary>
    /// <remarks>
    /// 记录安全审计并抛出异常，宿主继续运行。
    /// </remarks>
    /// <exception cref="InvalidOperationException">插件代码调用时抛出</exception>
    public void StopApplication()
    {
        FurionSecurityAudit.Denied("host.lifecycle", _pluginId, "StopApplication");
        throw new InvalidOperationException("Plugin code may not stop the host.");
    }
}
