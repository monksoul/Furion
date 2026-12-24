// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Pipeline;

/// <summary>
/// 原生请求限时与看门狗之间的协调标记
/// </summary>
/// <remarks>
/// 原生限时已写超时响应时置标记，看门狗读到后不中断连接。
/// </remarks>
internal static class FurionTimeoutCoordination
{
    /// <summary>
    /// 原生限时已处理超时响应的上下文项键
    /// </summary>
    internal const string NativeTimeoutResponseItemKey = "Furion.Timeout.NativeResponseWritten";
}
