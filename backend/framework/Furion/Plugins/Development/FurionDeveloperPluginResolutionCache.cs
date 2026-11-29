// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Development;

/// <summary>
/// 开发模式插件解析结果缓存
/// </summary>
/// <remarks>
/// 并发调用只解析一次。
/// 解析失败不缓存，下次调用重新解析。
/// </remarks>
internal sealed class FurionDeveloperPluginResolutionCache
{
    /// <summary>
    /// 已缓存的解析结果
    /// </summary>
    private Lazy<FurionDeveloperPluginResolution>? _resolution;

    /// <summary>
    /// 获取解析结果，首次调用时解析
    /// </summary>
    /// <param name="resolve">首次调用时执行的解析委托</param>
    /// <returns>解析结果</returns>
    /// <exception cref="ArgumentNullException">解析委托为空时抛出</exception>
    public FurionDeveloperPluginResolution GetOrResolve(Func<FurionDeveloperPluginResolution> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        var cached = Volatile.Read(ref _resolution);
        if (cached is null)
        {
            var created = new Lazy<FurionDeveloperPluginResolution>(resolve, LazyThreadSafetyMode.ExecutionAndPublication);
            cached = Interlocked.CompareExchange(ref _resolution, created, null) ?? created;
        }

        try
        {
            return cached.Value;
        }
        catch
        {
            Interlocked.CompareExchange(ref _resolution, null, cached);
            throw;
        }
    }
}
