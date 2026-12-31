// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;
using Microsoft.Extensions.Time.Testing;

namespace Furion.Tests;

/// <summary>
/// 请求随机串重放记录测试
/// </summary>
/// <remarks>
/// 分区计数随过期回收。
/// </remarks>
public sealed class FurionRequestNonceStoreTests
{
    /// <summary>
    /// 验证过期分区计数被回收
    /// </summary>
    [Test]
    public async Task TryConsume_ExpiredPartition_RemovesPartitionCount()
    {
        var timeProvider = new FakeTimeProvider();
        var options = new FurionOptions();
        options.RequestSecurity.SignatureNonceCleanupInterval = 1;
        var store = new FurionRequestNonceStore(timeProvider, options);

        await Assert.That(store.TryConsume("nonce-1", 1, "partition-1")).IsFalse();
        await Assert.That(store.TrackedPartitionCount).IsEqualTo(1);

        timeProvider.Advance(TimeSpan.FromSeconds(3));
        await Assert.That(store.TryConsume("nonce-2", 1, "partition-2")).IsFalse();

        await Assert.That(store.TrackedPartitionCount).IsEqualTo(1);
    }

    /// <summary>
    /// 验证记录在窗口到期后可再次登记
    /// </summary>
    [Test]
    public async Task TryConsume_WindowExpired_AllowsSameNonceAgain()
    {
        var timeProvider = new FakeTimeProvider();
        var options = new FurionOptions();
        options.RequestSecurity.SignatureNonceCleanupInterval = 1;
        var store = new FurionRequestNonceStore(timeProvider, options);

        await Assert.That(store.TryConsume("nonce-window", 1)).IsFalse();
        timeProvider.Advance(TimeSpan.FromMilliseconds(1500));
        await Assert.That(store.TryConsume("nonce-trigger", 1)).IsFalse();
        await Assert.That(store.TryConsume("nonce-window", 1)).IsFalse();
    }

    /// <summary>
    /// 验证不同分区的同名随机串互不判重
    /// </summary>
    [Test]
    public async Task TryConsume_SameNonceDifferentPartitions_BothAccepted()
    {
        var store = new FurionRequestNonceStore(new FakeTimeProvider());

        await Assert.That(store.TryConsume("nonce-shared", 60, "token-a")).IsFalse();
        await Assert.That(store.TryConsume("nonce-shared", 60, "token-b")).IsFalse();
        await Assert.That(store.TryConsume("nonce-shared", 60, "token-a")).IsTrue();
    }

    /// <summary>
    /// 验证单分区写满只拒绝该分区，其他分区照常通过
    /// </summary>
    [Test]
    public async Task TryConsume_PartitionCapacityFull_IsolatesOtherPartitions()
    {
        var options = new FurionOptions();
        options.RequestSecurity.SignatureNonceCleanupInterval = 1;
        options.RequestSecurity.SignatureNonceCapacity = 16;
        options.RequestSecurity.SignatureNoncePartitionCapacity = 1;
        var store = new FurionRequestNonceStore(new FakeTimeProvider(), options);

        await Assert.That(store.TryConsume("a-1", 60, "partition-a")).IsFalse();
        await Assert.That(store.TryConsume("a-2", 60, "partition-a")).IsTrue();
        await Assert.That(store.TryConsume("b-1", 60, "partition-b")).IsFalse();
    }

    /// <summary>
    /// 验证容量选项校验拒绝非法值
    /// </summary>
    [Test]
    public async Task Options_NonceCapacity_RejectsInvalidValues()
    {
        var zeroCapacity = new FurionOptions();
        zeroCapacity.RequestSecurity.SignatureNonceCapacity = 0;
        var oversizedPartition = new FurionOptions();
        oversizedPartition.RequestSecurity.SignatureNonceCapacity = 4;
        oversizedPartition.RequestSecurity.SignatureNoncePartitionCapacity = 8;

        await Assert.That(() => zeroCapacity.Validate()).ThrowsExactly<ArgumentOutOfRangeException>();
        await Assert.That(() => oversizedPartition.Validate()).ThrowsExactly<ArgumentOutOfRangeException>();
    }
}
