// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.TestSupport;

/// <summary>
/// 测试分类名
/// </summary>
/// <remarks>
/// 分类名同时是测试过滤标识。
/// 规模用例只在规模档运行，内存探针用例在常规档按条件跳过。
/// </remarks>
public static class FurionTestCategories
{
    /// <summary>
    /// 规模用例
    /// </summary>
    public const string Scale = "Scale";

    /// <summary>
    /// 端到端演练用例
    /// </summary>
    public const string E2E = "E2E";

    /// <summary>
    /// 内存探针用例
    /// </summary>
    public const string MemoryProbe = "MemoryProbe";

    /// <summary>
    /// 依赖装载上下文回收墙钟时间的用例
    /// </summary>
    /// <remarks>
    /// 覆盖率插桩会改变 GC 与终结器时序，这类用例只在常规与规模档验收运行，不参与覆盖率采集。
    /// </remarks>
    public const string GcTiming = "GcTiming";
}
