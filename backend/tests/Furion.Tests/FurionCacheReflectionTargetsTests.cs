// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;

namespace Furion.Tests;

/// <summary>
/// 缓存锚点剔除的框架类型自检测试
/// </summary>
/// <remarks>
/// 剔除按类型名识别框架内部缓存，原生命名变化没有编译期信号，必须显式自检。
/// 自检按定义读取类型，internal 类型同样可见。
/// </remarks>
public sealed class FurionCacheReflectionTargetsTests
{
    /// <summary>
    /// 验证当前运行时剔除依赖的框架类型全部存在
    /// </summary>
    [Test]
    public async Task FindMissing_CurrentRuntime_ReturnsEmpty()
    {
        var missing = FurionCacheReflectionTargets.FindMissing();

        await Assert.That(missing).IsEmpty()
            .Because("cache anchor eviction targets must exist on the running framework, otherwise eviction silently degrades");
    }

    /// <summary>
    /// 验证不存在的类型名会被报告为缺失
    /// </summary>
    [Test]
    public async Task FindMissing_UnknownName_IsReported()
    {
        var missing = FurionCacheReflectionTargets.FindMissing(["NoSuchFurionCacheAnchorType"]);

        await Assert.That(missing).IsEquivalentTo(["NoSuchFurionCacheAnchorType"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证既定类型名清单覆盖两种框架缓存
    /// </summary>
    [Test]
    public async Task TypeNames_CoverFrameworkCaches()
    {
        await Assert.That(FurionCacheReflectionTargets.TypeNames)
            .IsEquivalentTo(["ControllerActionInvokerCache", "DynamicControllerEndpointMatcherPolicy"], CollectionOrdering.Matching);
    }
}
