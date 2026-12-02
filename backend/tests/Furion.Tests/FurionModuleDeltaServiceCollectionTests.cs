// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 模块装配期增量服务集合的测试
/// </summary>
/// <remarks>
/// 装配失败或超时后视图断开，晚到的写入不得改写宿主集合。
/// 装配成功提交后插入被拒绝，删除与替换仍作用于宿主集合。
/// </remarks>
public sealed class FurionModuleDeltaServiceCollectionTests
{
    /// <summary>
    /// 验证断开后删除、替换与插入都不改写宿主集合
    /// </summary>
    [Test]
    public async Task DetachedView_LateWrites_DoNotTouchHostCollection()
    {
        var original = ServiceDescriptor.Singleton<IServiceProvider>(new ServiceCollection().BuildServiceProvider());
        var replacement = ServiceDescriptor.Transient<IServiceScopeFactory>(_ => throw new NotSupportedException());
        var host = new List<ServiceDescriptor> { original };
        var delta = new FurionModuleDeltaServiceCollection(host);
        delta.Detach();

        var removed = delta.Remove(original);
        delta.RemoveAt(0);
        delta[0] = replacement;
        delta.Insert(0, replacement);

        await Assert.That(removed).IsFalse();
        await Assert.That(host.Count).IsEqualTo(1);
        await Assert.That(host[0]).IsSameReferenceAs(original);
    }

    /// <summary>
    /// 验证断开前的增量写入在断开后被丢弃
    /// </summary>
    [Test]
    public async Task Detach_DropsPendingRegistrations()
    {
        var host = new List<ServiceDescriptor>();
        var delta = new FurionModuleDeltaServiceCollection(host);
        delta.Add(ServiceDescriptor.Singleton<IServiceProvider>(new ServiceCollection().BuildServiceProvider()));

        delta.Detach();

        await Assert.That(delta.Count).IsEqualTo(0);
        await Assert.That(host.Count).IsEqualTo(0);
    }

    /// <summary>
    /// 验证提交后插入被拒且宿主集合不变
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CommittedView_Insert_IsRejected(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var host = new List<ServiceDescriptor>();
        var delta = new FurionModuleDeltaServiceCollection(host);
        delta.Add(ServiceDescriptor.Singleton<IServiceProvider>(new ServiceCollection().BuildServiceProvider()));
        delta.Commit();
        var late = ServiceDescriptor.Transient<IServiceScopeFactory>(_ => throw new NotSupportedException());

        var exception = (await Assert.That(() => delta.Insert(0, late)).ThrowsExactly<InvalidOperationException>())!;

        await Assert.That(exception.Message).Contains("committed");
        await Assert.That(host.Count).IsEqualTo(1);
    }

    /// <summary>
    /// 验证删除会直接落到宿主集合且断开不回滚
    /// </summary>
    /// <remarks>
    /// 增量视图只缓冲新增，删除与替换直接改宿主集合，装配失败时无法恢复。
    /// </remarks>
    [Test]
    public async Task Detach_DoesNotRestoreHostRemoval()
    {
        var original = ServiceDescriptor.Singleton<IServiceProvider>(new ServiceCollection().BuildServiceProvider());
        var host = new List<ServiceDescriptor> { original };
        var delta = new FurionModuleDeltaServiceCollection(host);

        var removed = delta.Remove(original);
        delta.Detach();

        await Assert.That(removed).IsTrue();
        await Assert.That(host).IsEmpty();
    }

    /// <summary>
    /// 验证提交后仍可删除宿主集合条目
    /// </summary>
    [Test]
    public async Task CommittedView_StillRemovesHostEntries()
    {
        var original = ServiceDescriptor.Singleton<IServiceProvider>(new ServiceCollection().BuildServiceProvider());
        var host = new List<ServiceDescriptor> { original };
        var delta = new FurionModuleDeltaServiceCollection(host);
        delta.Commit();

        var removed = delta.Remove(original);

        await Assert.That(removed).IsTrue();
        await Assert.That(host.Count).IsEqualTo(0);
    }
}
