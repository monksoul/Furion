// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 看门狗超时处置
/// </summary>
/// <remarks>
/// 每个值表示超时后框架对这次调用的处理方式。
/// </remarks>
public enum FurionWatchdogDisposition
{
    /// <summary>
    /// 未设置或无法识别
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 取消并放弃等待
    /// </summary>
    Canceled = 1,

    /// <summary>
    /// 放弃观察
    /// </summary>
    Abandoned = 2,

    /// <summary>
    /// 响应未开始，回写 504
    /// </summary>
    GatewayTimeout = 3,

    /// <summary>
    /// 响应已开始，断开连接
    /// </summary>
    HardAbort = 4
}
