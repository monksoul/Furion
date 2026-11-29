// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.Caching;

/// <summary>
/// 缓存驱逐规则经验证的运行时版本区间
/// </summary>
/// <remarks>
/// 跨主版本的运行时内部结构未经验证。
/// </remarks>
/// <param name="MinimumVersion">区间下限，包含下限版本</param>
/// <param name="MaximumVersion">区间上限，不包含上限版本</param>
internal readonly record struct FurionCacheEvictionRuntimeRange(Version MinimumVersion, Version MaximumVersion)
{
    /// <summary>
    /// 判断运行时版本是否落在区间内
    /// </summary>
    /// <param name="runtimeVersion">待判断的运行时版本</param>
    /// <returns>落在区间内返回真，否则返回假</returns>
    /// <exception cref="ArgumentNullException">运行时版本为空时抛出</exception>
    public bool Contains(Version runtimeVersion)
    {
        ArgumentNullException.ThrowIfNull(runtimeVersion);
        return runtimeVersion >= MinimumVersion && runtimeVersion < MaximumVersion;
    }

    /// <summary>
    /// 区间的可读描述
    /// </summary>
    /// <remarks>
    /// 包含下限，不包含上限。
    /// </remarks>
    /// <returns>形如 11.0 到 12.0 的区间</returns>
    public override string ToString()
    {
        return "[" + MinimumVersion + "," + MaximumVersion + ")";
    }
}
