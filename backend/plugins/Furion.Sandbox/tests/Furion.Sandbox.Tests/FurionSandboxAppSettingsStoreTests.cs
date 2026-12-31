// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events;
using Furion.Events.Records;
using Furion.Plugins.Registry.Events;
using Furion.Sandbox.Models;
using Furion.Sandbox.Settings;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 应用设置存储测试
/// </summary>
public sealed class FurionSandboxAppSettingsStoreTests
{
    /// <summary>
    /// 验证文件不存在时读到空设置
    /// </summary>
    [Test]
    public async Task Read_MissingFile_ReturnsEmpty()
    {
        using var directory = new TempDirectory();
        var store = new FurionSandboxAppSettingsStore(directory.Root);

        var settings = store.Read();

        await Assert.That(settings.PinnedPluginIds).IsEmpty();
        await Assert.That(settings.Groups).IsEmpty();
        await Assert.That(settings.UngroupedPluginIds).IsEmpty();
        await Assert.That(settings.Aliases).IsEmpty();
    }

    /// <summary>
    /// 验证保存后能读回同样的设置
    /// </summary>
    [Test]
    public async Task Save_RoundTripsSettings()
    {
        using var directory = new TempDirectory();
        var store = new FurionSandboxAppSettingsStore(directory.Root);

        var saved = store.Save(new FurionSandboxAppSettings(
            ["pin-a", "pin-b"],
            [new FurionSandboxAppMenuGroup("Ops", ["plugin-a", "plugin-b"])],
            ["plugin-c"],
            new Dictionary<string, string>(StringComparer.Ordinal) { ["plugin-a"] = "Docs" }));

        await Assert.That(saved.PinnedPluginIds).IsEquivalentTo(["pin-a", "pin-b"]);
        var reloaded = new FurionSandboxAppSettingsStore(directory.Root).Read();
        await Assert.That(reloaded.PinnedPluginIds).IsEquivalentTo(["pin-a", "pin-b"]);
        await Assert.That(reloaded.Groups).HasSingleItem();
        await Assert.That(reloaded.Groups[0].Name).IsEqualTo("Ops");
        await Assert.That(reloaded.Groups[0].PluginIds).IsEquivalentTo(["plugin-a", "plugin-b"]);
        await Assert.That(reloaded.UngroupedPluginIds).IsEquivalentTo(["plugin-c"]);
        await Assert.That(reloaded.Aliases["plugin-a"]).IsEqualTo("Docs");
    }

    /// <summary>
    /// 验证空分组丢弃且同一插件只留在最先出现的分组
    /// </summary>
    [Test]
    public async Task Save_DropsEmptyGroupsAndDuplicatePlugins()
    {
        using var directory = new TempDirectory();
        var store = new FurionSandboxAppSettingsStore(directory.Root);

        var saved = store.Save(new FurionSandboxAppSettings(
            ["pin-a", "pin-a"],
            [
                new FurionSandboxAppMenuGroup("Empty", []),
                new FurionSandboxAppMenuGroup("First", ["plugin-a", "plugin-a"]),
                new FurionSandboxAppMenuGroup("Second", ["plugin-a", "plugin-b"])
            ],
            ["plugin-a", "plugin-c"],
            new Dictionary<string, string>(StringComparer.Ordinal) { ["plugin-a"] = "  ", ["plugin-c"] = " Ops " }));

        await Assert.That(saved.PinnedPluginIds).IsEquivalentTo(["pin-a"]);
        await Assert.That(saved.Groups).Count().IsEqualTo(2);
        await Assert.That(saved.Groups[0].Name).IsEqualTo("First");
        await Assert.That(saved.Groups[0].PluginIds).IsEquivalentTo(["plugin-a"]);
        await Assert.That(saved.Groups[1].PluginIds).IsEquivalentTo(["plugin-b"]);
        await Assert.That(saved.UngroupedPluginIds).IsEquivalentTo(["plugin-c"]);
        await Assert.That(saved.Aliases).HasSingleItem();
        await Assert.That(saved.Aliases["plugin-c"]).IsEqualTo("Ops");
    }

    /// <summary>
    /// 验证空白分组名与超长分组名被拒绝
    /// </summary>
    [Test]
    public async Task Save_InvalidGroupName_Throws()
    {
        using var directory = new TempDirectory();
        var store = new FurionSandboxAppSettingsStore(directory.Root);
        var oversized = new string('x', FurionSandboxAppSettingsStore.MaxGroupNameLength + 1);

        await Assert.That(() => store.Save(new FurionSandboxAppSettings([], [new FurionSandboxAppMenuGroup("  ", ["plugin-a"])], [], EmptyAliases())))
            .ThrowsExactly<ArgumentException>();
        await Assert.That(() => store.Save(new FurionSandboxAppSettings([], [new FurionSandboxAppMenuGroup(oversized, ["plugin-a"])], [], EmptyAliases())))
            .ThrowsExactly<ArgumentException>();
        await Assert.That(() => store.Save(new FurionSandboxAppSettings([], [], [], new Dictionary<string, string>(StringComparer.Ordinal) { ["plugin-a"] = oversized })))
            .ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证置顶、未归组、分组插件与别名超限时拒绝保存
    /// </summary>
    [Test]
    public async Task Save_OversizedCollections_ThrowsArgumentException()
    {
        using var directory = new TempDirectory();
        var store = new FurionSandboxAppSettingsStore(directory.Root);
        var pinned = Enumerable.Range(0, FurionSandboxAppSettingsStore.MaxPinned + 1).Select(static index => "pin-" + index).ToArray();
        var grouped = Enumerable.Range(0, FurionSandboxAppSettingsStore.MaxPluginsPerGroup + 1).Select(static index => "plugin-" + index).ToArray();
        var aliases = Enumerable.Range(0, FurionSandboxAppSettingsStore.MaxPluginsPerGroup + 1)
            .ToDictionary(static index => "plugin-" + index, static index => "Alias", StringComparer.Ordinal);

        var pinnedError = await Assert.That(() => store.Save(new FurionSandboxAppSettings(pinned, [], [], EmptyAliases())))
            .ThrowsExactly<ArgumentException>();
        await Assert.That(pinnedError!.ParamName).IsEqualTo(nameof(FurionSandboxAppSettings.PinnedPluginIds));

        var groupedError = await Assert.That(() => store.Save(new FurionSandboxAppSettings([], [new FurionSandboxAppMenuGroup("Ops", grouped)], [], EmptyAliases())))
            .ThrowsExactly<ArgumentException>();
        await Assert.That(groupedError!.ParamName).IsEqualTo(nameof(FurionSandboxAppSettings.Groups));

        var ungroupedError = await Assert.That(() => store.Save(new FurionSandboxAppSettings([], [], grouped, EmptyAliases())))
            .ThrowsExactly<ArgumentException>();
        await Assert.That(ungroupedError!.ParamName).IsEqualTo(nameof(FurionSandboxAppSettings.UngroupedPluginIds));

        var aliasError = await Assert.That(() => store.Save(new FurionSandboxAppSettings([], [], [], aliases)))
            .ThrowsExactly<ArgumentException>();
        await Assert.That(aliasError!.ParamName).IsEqualTo(nameof(FurionSandboxAppSettings.Aliases));
    }

    /// <summary>
    /// 验证设置文件数量超限时读回空设置
    /// </summary>
    [Test]
    public async Task Read_OversizedStoredSettings_ReturnsEmpty()
    {
        using var directory = new TempDirectory();
        var pinned = Enumerable.Range(0, FurionSandboxAppSettingsStore.MaxPinned + 1).Select(static index => "\"pin-" + index + "\"");
        await File.WriteAllTextAsync(
            Path.Combine(directory.Root, FurionSandboxAppSettingsStore.FileName),
            "{\"pinnedPluginIds\":[" + string.Join(",", pinned) + "]}");

        var settings = new FurionSandboxAppSettingsStore(directory.Root).Read();

        await Assert.That(settings.PinnedPluginIds).IsEmpty();
    }

    /// <summary>
    /// 验证摘掉插件后空分组一并删除并落盘
    /// </summary>
    [Test]
    public async Task RemovePlugin_DropsEmptyGroupsAndPersists()
    {
        using var directory = new TempDirectory();
        var store = new FurionSandboxAppSettingsStore(directory.Root);
        _ = store.Save(new FurionSandboxAppSettings(
            ["plugin-a", "plugin-b"],
            [
                new FurionSandboxAppMenuGroup("Ops", ["plugin-a"]),
                new FurionSandboxAppMenuGroup("Docs", ["plugin-b"])
            ],
            ["plugin-c"],
            new Dictionary<string, string>(StringComparer.Ordinal) { ["plugin-a"] = "Ops", ["plugin-c"] = "Mail" }));

        await Assert.That(store.RemovePlugin("plugin-a")).IsTrue();

        var reloaded = new FurionSandboxAppSettingsStore(directory.Root).Read();
        await Assert.That(reloaded.PinnedPluginIds).IsEquivalentTo(["plugin-b"]);
        await Assert.That(reloaded.Groups).HasSingleItem();
        await Assert.That(reloaded.Groups[0].Name).IsEqualTo("Docs");
        await Assert.That(reloaded.UngroupedPluginIds).IsEquivalentTo(["plugin-c"]);
        await Assert.That(reloaded.Aliases.ContainsKey("plugin-a")).IsFalse();
        await Assert.That(reloaded.Aliases["plugin-c"]).IsEqualTo("Mail");
        await Assert.That(store.RemovePlugin("plugin-a")).IsFalse();
    }

    /// <summary>
    /// 验证卸载事件触发后同步摘掉插件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SubscribeUninstall_RemovesUninstalledPlugin(CancellationToken cancellationToken)
    {
        using var directory = new TempDirectory();
        var store = new FurionSandboxAppSettingsStore(directory.Root);
        _ = store.Save(new FurionSandboxAppSettings(["plugin-a"], [new FurionSandboxAppMenuGroup("Ops", ["plugin-a"])], [], EmptyAliases()));
        var bus = new RecordingEventBus();
        using var subscription = store.SubscribeUninstall(bus, "furion-sandbox");

        await bus.PublishAsync(new FurionPluginUninstalledEvent("plugin-a", "1.0.0", false, null), cancellationToken);

        await Assert.That(store.Read().PinnedPluginIds).IsEmpty();
        await Assert.That(store.Read().Groups).IsEmpty();
    }

    /// <summary>
    /// 空别名表
    /// </summary>
    /// <returns>没有别名的表</returns>
    private static Dictionary<string, string> EmptyAliases() => new(StringComparer.Ordinal);

    /// <summary>
    /// 测试用的临时目录
    /// </summary>
    private sealed class TempDirectory : IDisposable
    {
        /// <summary>
        /// 创建临时目录
        /// </summary>
        public TempDirectory()
        {
            Root = Path.Combine(Path.GetTempPath(), "furion-app-settings-" + Guid.NewGuid().ToString("N"));
            _ = Directory.CreateDirectory(Root);
        }

        /// <summary>
        /// 临时目录路径
        /// </summary>
        public string Root { get; }

        /// <inheritdoc />
        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _ = exception;
            }
        }
    }
}

/// <summary>
/// 只实现订阅、广播与投递统计的测试事件总线
/// </summary>
internal sealed class RecordingEventBus : IFurionEventBus
{
    /// <summary>
    /// 已登记的订阅处理器
    /// </summary>
    private readonly List<(Type EventType, Func<object, CancellationToken, Task> Handler)> _handlers = [];

    /// <summary>
    /// 投递统计结果
    /// </summary>
    public FurionEventDeliveryStatistics Statistics { get; set; } = new(0, 0, 0, 0, 0, 0);

    /// <inheritdoc />
    public IDisposable Subscribe<T>(Func<T, CancellationToken, Task> handler, string? ownerPluginId = null)
    {
        ArgumentNullException.ThrowIfNull(handler);
        var entry = (typeof(T), (Func<object, CancellationToken, Task>)((payload, token) => handler((T)payload, token)));
        _handlers.Add(entry);
        return new Subscription(() => _handlers.Remove(entry));
    }

    /// <inheritdoc />
    public async Task PublishAsync<T>(T payload, CancellationToken cancellationToken = default)
    {
        foreach (var (eventType, handler) in _handlers.ToArray())
        {
            if (eventType == typeof(T))
            {
                await handler(payload!, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <inheritdoc />
    public Task PublishToAsync<T>(string pluginId, T payload, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task PublishToTargetAsync<T>(FurionEventTarget target, T payload, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task PublishOrderedAsync<T>(T payload, string partitionKey, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    /// <inheritdoc />
    public IReadOnlyList<FurionEventSubscriptionSnapshot> GetSubscriptions(FurionEventSubscriptionQuery? query = null) => throw new NotSupportedException();

    /// <inheritdoc />
    public FurionEventDeliveryStatistics GetDeliveryStatistics(string? pluginId = null) => Statistics;

    /// <summary>
    /// 取消订阅句柄
    /// </summary>
    /// <param name="onDispose">释放时执行的委托</param>
    private sealed class Subscription(Action onDispose) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => onDispose();
    }
}
