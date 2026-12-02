// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Storage;

namespace Furion.Tests;

/// <summary>
/// 内存插件存储的测试
/// </summary>
/// <remarks>
/// 存储只放在内存里，进程退出后记录全部丢失。
/// 加载按安装时间升序返回记录，同一插件重复保存会替换旧记录。
/// </remarks>
public sealed class FurionInMemoryPluginStoreTests
{
    /// <summary>
    /// 构建插件记录
    /// </summary>
    /// <param name="id">插件标识</param>
    /// <param name="installedAt">安装时间</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord Record(string id, DateTimeOffset installedAt) => new()
    {
        PluginId = id,
        Manifest = TestHelpers.Manifest(id),
        State = FurionPluginState.Enabled,
        InstallPath = "path",
        InstalledAtUtc = installedAt
    };

    /// <summary>
    /// 验证空存储加载为空
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LoadAsync_EmptyStore_ReturnsEmpty(CancellationToken cancellationToken) => await Assert.That(await new FurionInMemoryPluginStore().LoadAsync(cancellationToken)).IsEmpty();

    /// <summary>
    /// 验证保存后可按安装时间排序加载
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LoadAsync_AfterSaves_ReturnsOrderedRecords(CancellationToken cancellationToken)
    {
        var store = new FurionInMemoryPluginStore();
        await store.SaveAsync(Record("a", new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero)), cancellationToken);
        await store.SaveAsync(Record("b", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)), cancellationToken);

        var records = await store.LoadAsync(cancellationToken);

        await Assert.That(records.Select(record => record.PluginId)).IsEquivalentTo(["b", "a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证重复保存替换记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SaveAsync_SamePlugin_ReplacesRecord(CancellationToken cancellationToken)
    {
        var store = new FurionInMemoryPluginStore();
        await store.SaveAsync(Record("a", DateTimeOffset.UnixEpoch), cancellationToken);
        await store.SaveAsync(Record("a", DateTimeOffset.UnixEpoch.AddDays(1)), cancellationToken);

        var records = await store.LoadAsync(cancellationToken);

        await Assert.That(records).HasSingleItem();
        await Assert.That(records[0].InstalledAtUtc).IsEqualTo(DateTimeOffset.UnixEpoch.AddDays(1));
    }

    /// <summary>
    /// 验证删除移除记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeleteAsync_RemovesRecord(CancellationToken cancellationToken)
    {
        var store = new FurionInMemoryPluginStore();
        await store.SaveAsync(Record("a", DateTimeOffset.UnixEpoch), cancellationToken);

        await store.DeleteAsync("a", cancellationToken);

        await Assert.That(await store.LoadAsync(cancellationToken)).IsEmpty();
    }

    /// <summary>
    /// 验证保存空记录抛出参数空异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SaveAsync_NullRecord_ThrowsArgumentNullException(CancellationToken cancellationToken)
    {
        var exception = (await Assert.That(() => new FurionInMemoryPluginStore().SaveAsync(null!, cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("record");
    }

    /// <summary>
    /// 验证删除空白插件标识抛出参数异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeleteAsync_BlankPluginId_ThrowsArgumentException(CancellationToken cancellationToken)
    {
        var exception = (await Assert.That(() => new FurionInMemoryPluginStore().DeleteAsync(" ", cancellationToken)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
    }

    /// <summary>
    /// 验证取消令牌使加载取消
    /// </summary>
    [Test]
    public async Task LoadAsync_CanceledToken_ThrowsOperationCanceled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.That(async () => await new FurionInMemoryPluginStore().LoadAsync(cts.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>
    /// 验证取消令牌使保存取消
    /// </summary>
    [Test]
    public async Task SaveAsync_CanceledToken_ThrowsOperationCanceled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.That(() => new FurionInMemoryPluginStore().SaveAsync(Record("a", DateTimeOffset.UnixEpoch), cts.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>
    /// 验证取消令牌使删除取消
    /// </summary>
    [Test]
    public async Task DeleteAsync_CanceledToken_ThrowsOperationCanceled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.That(() => new FurionInMemoryPluginStore().DeleteAsync("a", cts.Token)).Throws<OperationCanceledException>();
    }
}
