// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Parallel.Tests;

/// <summary>
/// 并行会合测试
/// </summary>
/// <remarks>
/// 同一个测试类内的两个用例不带 <c>[NotInParallel]</c>，按 TUnit 默认并行执行。
/// 分片运行时同一个类落在同一分片内，会合不受分片影响。
/// </remarks>
public sealed class FurionParallelRendezvousTests
{
    /// <summary>
    /// 验证本用例与同测试类另一用例并行会合
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Rendezvous_FirstParty_MeetsSecondParty(CancellationToken cancellationToken)
    {
        var arrived = await ParallelRendezvous.ArriveAsync(cancellationToken);
        await Assert.That(arrived).IsGreaterThanOrEqualTo(2)
            .Because("tests without the assembly-level serial constraint must execute in parallel");
    }

    /// <summary>
    /// 验证本用例与同测试类另一用例并行会合
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Rendezvous_SecondParty_MeetsFirstParty(CancellationToken cancellationToken)
    {
        var arrived = await ParallelRendezvous.ArriveAsync(cancellationToken);
        await Assert.That(arrived).IsGreaterThanOrEqualTo(2)
            .Because("tests without the assembly-level serial constraint must execute in parallel");
    }
}
