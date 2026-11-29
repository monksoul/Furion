// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Loading;

/// <summary>
/// 插件激活尝试失败异常
/// </summary>
/// <remarks>
/// 装载、入口构造或激活失败时抛出。
/// </remarks>
/// <param name="loadContextReference">本次装载上下文弱引用</param>
/// <param name="inner">原始失败异常</param>
/// <param name="unloadDeferred">是否已推迟卸载装载上下文，默认假</param>
internal sealed class FurionPluginActivationAttemptException(
    WeakReference<AssemblyLoadContext> loadContextReference,
    Exception inner,
    bool unloadDeferred = false) : Exception(inner.Message, inner)
{
    /// <summary>
    /// 本次装载上下文弱引用
    /// </summary>
    public WeakReference<AssemblyLoadContext> LoadContextReference { get; } = loadContextReference;

    /// <summary>
    /// 是否已推迟卸载装载上下文，默认假
    /// </summary>
    /// <remarks>
    /// 为真时装载上下文保留到宿主重启，插件登记待重启。
    /// </remarks>
    public bool UnloadDeferred { get; } = unloadDeferred;
}
