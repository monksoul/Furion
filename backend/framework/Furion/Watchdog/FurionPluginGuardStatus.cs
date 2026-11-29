// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 插件边界调用结束时的状态分类
/// </summary>
/// <remarks>
/// 取消与超时都算调用结束，不算成功。
/// </remarks>
internal enum FurionPluginGuardStatus
{
    /// <summary>
    /// 限时内正常完成
    /// </summary>
    Completed = 0,

    /// <summary>
    /// 调用被取消而结束
    /// </summary>
    Canceled = 1,

    /// <summary>
    /// 超过限时被放弃
    /// </summary>
    TimedOut = 2,

    /// <summary>
    /// 插件代码抛出未处理异常
    /// </summary>
    Faulted = 3
}
