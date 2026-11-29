// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 在途放弃调用计数的测试
/// </summary>
/// <remarks>
/// 并发结束的放弃调用每次都要把计数减一，减到零后移除条目。
/// 减到零后再次递减不产生负值。
/// </remarks>
public sealed class FurionPluginInvocationGuardCensusTests
{
    /// <summary>
    /// 验证并发结束的放弃调用计数最终归零
    /// </summary>
    [Test]
    public async Task Decrement_ConcurrentCompletions_ReachZero()
    {
        const string pluginId = "census-concurrent";
        try
        {
            for (var round = 0; round < 200; round++)
            {
                FurionAbandonedInvocationCensus.Clear(pluginId);
                FurionAbandonedInvocationCensus.Increment(pluginId);
                FurionAbandonedInvocationCensus.Increment(pluginId);
                using var barrier = new Barrier(2);
                var first = Task.Run(() =>
                {
                    barrier.SignalAndWait();
                    FurionAbandonedInvocationCensus.Decrement(pluginId);
                });
                var second = Task.Run(() =>
                {
                    barrier.SignalAndWait();
                    FurionAbandonedInvocationCensus.Decrement(pluginId);
                });

                await Task.WhenAll(first, second);

                await Assert.That(FurionAbandonedInvocationCensus.Count(pluginId)).IsEqualTo(0);
            }
        }
        finally
        {
            FurionAbandonedInvocationCensus.Clear(pluginId);
        }
    }

    /// <summary>
    /// 验证计数按插件分别记录
    /// </summary>
    [Test]
    public async Task IncrementAndCount_TracksEachPlugin()
    {
        const string firstPlugin = "census-first";
        const string secondPlugin = "census-second";
        try
        {
            FurionAbandonedInvocationCensus.Increment(firstPlugin);
            FurionAbandonedInvocationCensus.Increment(firstPlugin);
            FurionAbandonedInvocationCensus.Increment(secondPlugin);

            await Assert.That(FurionAbandonedInvocationCensus.Count(firstPlugin)).IsEqualTo(2);
            await Assert.That(FurionAbandonedInvocationCensus.Count(secondPlugin)).IsEqualTo(1);
        }
        finally
        {
            FurionAbandonedInvocationCensus.Clear(firstPlugin);
            FurionAbandonedInvocationCensus.Clear(secondPlugin);
        }
    }

    /// <summary>
    /// 验证未记录插件递减不产生负值
    /// </summary>
    [Test]
    public async Task Decrement_UnknownPlugin_KeepsZero()
    {
        const string pluginId = "census-unknown";
        try
        {
            FurionAbandonedInvocationCensus.Decrement(pluginId);

            await Assert.That(FurionAbandonedInvocationCensus.Count(pluginId)).IsEqualTo(0);
        }
        finally
        {
            FurionAbandonedInvocationCensus.Clear(pluginId);
        }
    }
}
