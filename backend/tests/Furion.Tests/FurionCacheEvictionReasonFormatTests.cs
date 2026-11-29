// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;

namespace Furion.Tests;

/// <summary>
/// 缓存剔除日志原因格式化的测试
/// </summary>
/// <remarks>
/// 一次卸载可能登记很多失败原因，日志只展示前几条，其余折叠为数量。
/// </remarks>
public sealed class FurionCacheEvictionReasonFormatTests
{
    /// <summary>
    /// 超过展示上限时折叠剩余数量
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>测试任务</returns>
    [Test]
    public async Task FormatEvictionReasons_CapsLongLists(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var reasons = Enumerable.Range(1, 27).Select(static index => "reason-" + index).ToArray();

        var text = FurionCacheAnchorReleaser.FormatEvictionReasons(reasons, 0);

        await Assert.That(text).Contains("reason-1");
        await Assert.That(text).Contains("reason-5");
        await Assert.That(text).Contains("and 22 more");
        await Assert.That(text).DoesNotContain("reason-6");
    }

    /// <summary>
    /// 跳过前面已由别的锚点登记的原因
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>测试任务</returns>
    [Test]
    public async Task FormatEvictionReasons_SkipsAlreadyReportedReasons(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var reasons = Enumerable.Range(1, 8).Select(static index => "reason-" + index).ToArray();

        var text = FurionCacheAnchorReleaser.FormatEvictionReasons(reasons, 2);

        await Assert.That(text).DoesNotContain("reason-1");
        await Assert.That(text).Contains("reason-3");
        await Assert.That(text).Contains("and 1 more");
    }

    /// <summary>
    /// 没有新增原因时返回空串
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>测试任务</returns>
    [Test]
    public async Task FormatEvictionReasons_ReturnsEmptyWhenNothingNew(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var reasons = new[] { "reason-1", "reason-2" };

        var text = FurionCacheAnchorReleaser.FormatEvictionReasons(reasons, 2);

        await Assert.That(text).IsEmpty();
    }
}
