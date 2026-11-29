// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Runtime.CompilerServices;

namespace Furion.Tests;

/// <summary>
/// 限时等待目标被回收的助手测试
/// </summary>
/// <remarks>
/// 与串行宿主资源用例共用一把锁，运行时独占宿主资源。
/// 用例会主动触发回收并等结果，目标是否被回收决定返回。
/// 目标一直被强引用时按尝试上限返回，不会无限等待。
/// </remarks>
public sealed class FurionWaitForCollectionTests
{
    /// <summary>
    /// 验证空引用被拒绝
    /// </summary>
    [Test]
    public async Task WaitForCollection_Null_Throws()
    {
        var exception = (await Assert.That(() => TestHelpers.WaitForCollection(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("contextReference");
    }

    /// <summary>
    /// 验证已收集目标立即返回
    /// </summary>
    [Test]
    public async Task WaitForCollection_CollectedTarget_ReturnsQuickly()
    {
        var weak = CreateCollectedReference();
        TestHelpers.WaitForCollection(weak);

        await Assert.That(weak.IsAlive).IsFalse();
    }

    /// <summary>
    /// 验证落大对象堆且断根的目标仍被回收
    /// </summary>
    /// <remarks>
    /// 大数组超过八万千字节落大对象堆，卸载回收不得因大对象堆未压缩而误判存活。
    /// </remarks>
    [Test]
    public async Task WaitForCollection_UnrootedLargeObject_IsCollected()
    {
        var weak = CreateLargeObjectReference();
        TestHelpers.WaitForCollection(weak);

        await Assert.That(weak.IsAlive).IsFalse();
    }

    /// <summary>
    /// 创建已不可达目标的弱引用
    /// </summary>
    /// <remarks>
    /// 目标在独立方法内创建，返回后即不可达，便于回收验证。
    /// </remarks>
    /// <returns>弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CreateCollectedReference()
    {
        var target = new object();
        return new WeakReference(target);
    }

    /// <summary>
    /// 创建落大对象堆且不可达目标的弱引用
    /// </summary>
    /// <returns>弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CreateLargeObjectReference()
    {
        var large = new byte[90_000];
        return new WeakReference(large);
    }

    /// <summary>
    /// 验证被强引用的目标触发上限后返回
    /// </summary>
    /// <remarks>
    /// 防卡死。
    /// </remarks>
    [Test]
    public async Task WaitForCollection_RootedTarget_ReturnsAfterAttempts()
    {
        var target = new object();
        var weak = new WeakReference(target);

        TestHelpers.WaitForCollection(weak);

        await Assert.That(weak.IsAlive).IsTrue();
        GC.KeepAlive(target);
    }
}
