// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Parallel.Tests;

/// <summary>
/// 跨测试类并行会合测试
/// </summary>
/// <remarks>
/// 两个不同测试类的入口在同一用例内并发执行，共用会合点。
/// 任一类被串行执行时会合会在 10 秒后失败。
/// </remarks>
public sealed class FurionParallelCrossClassRendezvousTests
{
    /// <summary>
    /// 验证两个测试类的入口可以并发执行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ClassesExecuteConcurrently(CancellationToken cancellationToken)
    {
        var own = ParallelRendezvous.ArriveCrossClassAsync(cancellationToken);
        var other = ParallelCrossClassSecondParty.JoinAsync(cancellationToken);
        var arrived = await Task.WhenAll(own, other);

        await Assert.That(arrived[0]).IsGreaterThanOrEqualTo(2)
            .Because("two test classes must reach the shared rendezvous concurrently");
        await Assert.That(arrived[1]).IsGreaterThanOrEqualTo(2);
    }
}

/// <summary>
/// 跨测试类并行会合的另一方
/// </summary>
/// <remarks>
/// 只有一个静态入口，由 <see cref="FurionParallelCrossClassRendezvousTests" /> 并发调用。
/// </remarks>
public sealed class ParallelCrossClassSecondParty
{
    /// <summary>
    /// 到达跨类会合点
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>会合后已到达方数</returns>
    internal static async Task<int> JoinAsync(CancellationToken cancellationToken)
    {
        var arrived = await ParallelRendezvous.ArriveCrossClassAsync(cancellationToken);
        await Assert.That(arrived).IsGreaterThanOrEqualTo(2);
        return arrived;
    }
}
