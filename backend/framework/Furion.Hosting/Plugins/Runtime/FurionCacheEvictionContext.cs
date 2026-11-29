// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Reflection;
using System.Runtime.Loader;

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件缓存失效上下文
/// </summary>
/// <remarks>
/// 锚点释放缓存条目时拿到的输入。
/// </remarks>
public sealed class FurionCacheEvictionContext
{
    /// <summary>
    /// 创建缓存失效上下文
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="pluginAssembly">插件入口程序集</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="services">宿主服务提供器</param>
    /// <exception cref="ArgumentNullException">程序集、装载上下文或服务提供器为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public FurionCacheEvictionContext(string pluginId, Assembly pluginAssembly, AssemblyLoadContext loadContext, IServiceProvider services)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(pluginAssembly);
        ArgumentNullException.ThrowIfNull(loadContext);
        ArgumentNullException.ThrowIfNull(services);

        PluginId = pluginId;
        PluginAssembly = pluginAssembly;
        LoadContext = loadContext;
        Services = services;
    }

    /// <summary>
    /// 插件标识
    /// </summary>
    public string PluginId { get; }

    /// <summary>
    /// 插件入口程序集
    /// </summary>
    public Assembly PluginAssembly { get; }

    /// <summary>
    /// 插件装载上下文
    /// </summary>
    /// <remarks>
    /// 可回收程序集加载上下文，即 ALC。
    /// </remarks>
    public AssemblyLoadContext LoadContext { get; }

    /// <summary>
    /// 宿主服务提供器
    /// </summary>
    public IServiceProvider Services { get; }

    /// <summary>
    /// 找不到的清理目标记录
    /// </summary>
    private List<string>? _missingTargets;

    /// <summary>
    /// 记录一个找不到的清理目标
    /// </summary>
    /// <remarks>
    /// 只记录，不抛出，不中断卸载流程。
    /// 调用方按 <see cref="MissingTargets"/> 判断清理是否完整。
    /// </remarks>
    /// <param name="targetName">目标类型全名</param>
    /// <exception cref="ArgumentNullException">目标全名为 null 时抛出</exception>
    /// <exception cref="ArgumentException">目标全名为空或只含空白时抛出</exception>
    public void ReportMissingTarget(string targetName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetName);

        (_missingTargets ??= []).Add(targetName);
    }

    /// <summary>
    /// 找不到的清理目标清单
    /// </summary>
    /// <remarks>
    /// 没有记录时返回空集合。
    /// </remarks>
    public IReadOnlyList<string> MissingTargets => (IReadOnlyList<string>?)_missingTargets ?? Array.Empty<string>();

    /// <summary>
    /// 已记录的清理失败原因
    /// </summary>
    private List<string>? _failures;

    /// <summary>
    /// 记录一次清理失败
    /// </summary>
    /// <remarks>
    /// 锚点自己吞掉异常时必须调用一次，否则这次释放不会被记为失败。
    /// 只记录，不抛出，不中断卸载流程。
    /// </remarks>
    /// <param name="reason">失败原因</param>
    /// <exception cref="ArgumentNullException">失败原因传入 null 时抛出</exception>
    /// <exception cref="ArgumentException">失败原因传入空或只含空白时抛出</exception>
    public void ReportFailure(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        (_failures ??= []).Add(reason);
    }

    /// <summary>
    /// 已记录的清理失败原因
    /// </summary>
    /// <remarks>
    /// 没有记录时返回空集合。
    /// </remarks>
    public IReadOnlyList<string> Failures => (IReadOnlyList<string>?)_failures ?? Array.Empty<string>();

    /// <summary>
    /// 判断类型是否来自被卸载插件的装载上下文
    /// </summary>
    /// <param name="type">待判断类型</param>
    /// <returns>来自同一个装载上下文返回真，否则返回假</returns>
    /// <exception cref="ArgumentNullException">类型为空时抛出</exception>
    public bool Owns(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);

        return ReferenceEquals(AssemblyLoadContext.GetLoadContext(type.Assembly), LoadContext);
    }
}
