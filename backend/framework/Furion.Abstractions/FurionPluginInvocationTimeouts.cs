// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion;

/// <summary>
/// 插件单次调用限时的倍率边界
/// </summary>
/// <remarks>
/// 单次调用限时是统一限时的倍数，放大后不超过 <see cref="MaximumTimeout" />。
/// </remarks>
internal static class FurionPluginInvocationTimeouts
{
    /// <summary>
    /// 单次调用限时相对统一限时的最大倍数
    /// </summary>
    internal const int Multiplier = 10;

    /// <summary>
    /// 放大后的上限
    /// </summary>
    internal static readonly TimeSpan MaximumTimeout = TimeSpan.FromTicks(TimeSpan.MaxValue.Ticks / 2);

    /// <summary>
    /// 选项允许配置的最大统一限时
    /// </summary>
    internal static readonly TimeSpan MaximumConfiguredTimeout = TimeSpan.FromTicks(MaximumTimeout.Ticks / Multiplier);

    /// <summary>
    /// 最大统一限时的刻度数
    /// </summary>
    internal static long MaximumTimeoutTicks => MaximumConfiguredTimeout.Ticks;

    /// <summary>
    /// 按倍率放大限时并饱和到上限
    /// </summary>
    /// <param name="timeout">统一限时</param>
    /// <param name="multiplier">放大倍数</param>
    /// <returns>放大后的限时，不超过上限</returns>
    internal static TimeSpan Scale(TimeSpan timeout, int multiplier)
        => timeout.Ticks > MaximumTimeout.Ticks / multiplier
            ? MaximumTimeout
            : TimeSpan.FromTicks(timeout.Ticks * multiplier);
}
