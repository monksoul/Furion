// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Globalization;

namespace Furion.Tests;

/// <summary>
/// 自动发现观测存储上界的测试
/// </summary>
/// <remarks>
/// 覆盖单插件上限与所有插件合计上限两条路径。
/// </remarks>
public sealed class FurionDiscoveryStoreBoundsTests
{
    /// <summary>
    /// 验证多插件写入时合计条数不超过全局上限
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_ManyPlugins_RespectsGlobalLimit(CancellationToken cancellationToken)
    {
        var store = new FurionDiscoveryStore(new FurionDiscoveryOptions
        {
            PerPluginRecordLimit = 8,
            GlobalRecordLimit = 3,
            QueryResultLimit = 32
        });

        for (var index = 0; index < 8; index++)
        {
            await store.WriteAsync(Record("plugin-a", index), cancellationToken);
            await store.WriteAsync(Record("plugin-b", index), cancellationToken);
        }

        await Assert.That(store.Total).IsEqualTo(3);
        await Assert.That((await store.QueryAsync(new FurionDiscoveryQuery(), cancellationToken))).Count().IsEqualTo(3);
    }

    /// <summary>
    /// 验证单插件写满后按插件上限淘汰最旧记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_SamePlugin_RespectsPerPluginLimit(CancellationToken cancellationToken)
    {
        var store = new FurionDiscoveryStore(new FurionDiscoveryOptions
        {
            PerPluginRecordLimit = 2,
            GlobalRecordLimit = 16,
            QueryResultLimit = 32
        });

        for (var index = 0; index < 5; index++)
        {
            await store.WriteAsync(Record("plugin-a", index), cancellationToken);
        }

        await Assert.That(store.Total).IsEqualTo(2);
        var records = await store.QueryAsync(new FurionDiscoveryQuery(pluginId: "plugin-a"), cancellationToken);
        await Assert.That(records).Count().IsEqualTo(2);
        await Assert.That(records.Select(static record => record.ImplementationTypeName).ToArray()).IsEquivalentTo(["Type4", "Type3"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 创建一条发现记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="index">序号</param>
    /// <returns>发现记录</returns>
    private static FurionDiscoveryRecord Record(string pluginId, int index) => new(
        pluginId,
        "events",
        "Furion.Events.IFurionEventHandler",
        "Type" + index.ToString(CultureInfo.InvariantCulture),
        pluginId,
        FurionDiscoveryDeclarationKind.Attribute,
        FurionDiscoveryStatus.Active,
        null,
        DateTimeOffset.UnixEpoch.AddSeconds(index));
}
