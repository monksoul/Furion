// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 卸载回收压缩预算测试
/// </summary>
/// <remarks>
/// 普通回收能完成时不得压缩大对象堆，压缩只在普通回收失败后作为后备手段。
/// </remarks>
public sealed class FurionUnloadCollectionCompactionTests
{
    /// <summary>
    /// 验证普通回收成功时不触发大对象堆压缩
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CollectWithCompaction_NormalRecovery_SkipsCompaction(CancellationToken cancellationToken)
    {
        FurionPluginUnloadCollection.ResetCompactionAttemptCount();

        var succeeded = await FurionPluginUnloadCollection.CollectWithCompactionAsync(cancellationToken);

        await Assert.That(succeeded).IsTrue();
        await Assert.That(FurionPluginUnloadCollection.CompactionAttemptCount).IsEqualTo(0)
            .Because("a completed normal collection makes the blocking LOH compaction unnecessary");
    }
}
