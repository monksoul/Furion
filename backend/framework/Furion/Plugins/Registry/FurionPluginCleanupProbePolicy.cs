// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 待清理失败后的回收探测策略
/// </summary>
/// <remarks>
/// 失败次数为 1、2 或 4 的倍数时探测。
/// </remarks>
internal static class FurionPluginCleanupProbePolicy
{
    /// <summary>
    /// 首次连续失败允许的探测次数
    /// </summary>
    internal const int InitialProbes = 2;

    /// <summary>
    /// 探测间隔的失败次数
    /// </summary>
    internal const int ProbeInterval = 4;

    /// <summary>
    /// 判断本次失败是否触发回收探测
    /// </summary>
    /// <param name="attempts">累计失败次数</param>
    /// <returns>需要探测时返回真</returns>
    public static bool ShouldProbe(int attempts) =>
        attempts > 0 && (attempts <= InitialProbes || attempts % ProbeInterval == 0);
}
