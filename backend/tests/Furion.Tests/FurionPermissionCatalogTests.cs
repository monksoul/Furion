// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Scanning;
using Furion.Web.Authentication;

namespace Furion.Tests;

/// <summary>
/// 权限目录实现的测试
/// </summary>
/// <remarks>
/// 目录按归属插件标识拼完整权限码，插件清单变化或插件重载后重建。
/// 只接受权限特性本身的声明，缺权限短码的声明不登记。
/// </remarks>
public sealed class FurionPermissionCatalogTests
{
    /// <summary>
    /// 验证权限声明按归属插件拼完整码并按码排序
    /// </summary>
    [Test]
    public async Task List_QualifiesByPluginAndSorts()
    {
        var catalog = new FurionPermissionCatalog(new StubScanner(
            [new("acme", "1.0.0", "Acme")],
            [
                new("acme", "Acme.Sample", AttributeName, """{"permission":"sample.view","displayName":"Sample View"}"""),
                new("acme", "Acme.Child", AttributeName, """{"permission":"x.y"}""")
            ]));

        var entries = catalog.List();

        await Assert.That(entries.Count).IsEqualTo(2);
        await Assert.That(entries[0].Code).IsEqualTo("acme.sample.view");
        await Assert.That(entries[0].PluginId).IsEqualTo("acme");
        await Assert.That(entries[0].ShortCode).IsEqualTo("sample.view");
        await Assert.That(entries[0].DisplayName).IsEqualTo("Sample View");
        await Assert.That(entries[1].Code).IsEqualTo("acme.x.y");
        await Assert.That(entries[1].DisplayName).IsEqualTo("X Y");
    }

    /// <summary>
    /// 验证缺权限短码与别的特性的声明不登记
    /// </summary>
    [Test]
    public async Task List_SkipsDeclarationsWithoutPermission()
    {
        var catalog = new FurionPermissionCatalog(new StubScanner(
            [new("acme", "1.0.0", "Acme")],
            [
                new("acme", "Acme.Empty", AttributeName, """{"displayName":"No Permission"}"""),
                new("acme", "Acme.Other", "Acme.OtherAttribute", """{"permission":"other.view"}"""),
                new("acme", "Acme.Sample", AttributeName, """{"permission":"sample.view"}""")
            ]));

        var entries = catalog.List();

        var entry = (await Assert.That(entries).HasSingleItem())!;
        await Assert.That(entry.Code).IsEqualTo("acme.sample.view");
    }

    /// <summary>
    /// 验证已激活插件清单不变时复用上一份目录且不再扫描
    /// </summary>
    [Test]
    public async Task List_ReusesCatalogWhilePluginListUnchanged()
    {
        var scanner = new StubScanner(
            [new("acme", "1.0.0", "Acme")],
            [new("acme", "Acme.Sample", AttributeName, """{"permission":"sample.view"}""")]);
        var catalog = new FurionPermissionCatalog(scanner);

        var first = catalog.List();
        var second = catalog.List();

        await Assert.That(ReferenceEquals(first, second)).IsTrue();
        await Assert.That(scanner.ScanCount).IsEqualTo(1);
        await Assert.That(first).IsNotTypeOf<FurionPermissionDefinition[]>();
    }

    /// <summary>
    /// 验证已激活插件清单变化后重建目录
    /// </summary>
    [Test]
    public async Task List_RebuildsWhenPluginListChanges()
    {
        var scanner = new StubScanner(
            [new("acme", "1.0.0", "Acme")],
            [new("acme", "Acme.Sample", AttributeName, """{"permission":"sample.view"}""")]);
        var catalog = new FurionPermissionCatalog(scanner);

        var first = catalog.List();
        scanner.Plugins = [new("acme", "1.1.0", "Acme")];
        scanner.Attributes = [new("acme", "Acme.Sample", AttributeName, """{"permission":"sample.view"}""")];
        var second = catalog.List();

        await Assert.That(ReferenceEquals(first, second)).IsFalse();
        await Assert.That(scanner.ScanCount).IsEqualTo(2);
    }

    /// <summary>
    /// 验证插件重载后重建目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task List_RebuildsAfterReloadEvent(CancellationToken cancellationToken)
    {
        var scanner = new StubScanner(
            [new("acme", "1.0.0", "Acme")],
            [new("acme", "Acme.Sample", AttributeName, """{"permission":"sample.view"}""")]);
        var bus = new RecordingEventBus();
        var catalog = new FurionPermissionCatalog(scanner, bus);
        catalog.Subscribe();

        var first = catalog.List();
        scanner.Attributes =
        [
            new("acme", "Acme.Sample", AttributeName, """{"permission":"sample.view"}"""),
            new("acme", "Acme.Child", AttributeName, """{"permission":"x.y"}""")
        ];
        await bus.PublishAsync(new FurionPluginReloadedEvent("acme", "1.0.0"), cancellationToken);
        var second = catalog.List();

        await Assert.That(second.Count).IsEqualTo(2);
        await Assert.That(ReferenceEquals(first, second)).IsFalse();
        await Assert.That(scanner.ScanCount).IsEqualTo(2);
    }

    /// <summary>
    /// 权限特性的全名
    /// </summary>
    private static string AttributeName => typeof(FurionPermissionAttribute).FullName!;

    /// <summary>
    /// 测试用插件扫描器
    /// </summary>
    /// <param name="plugins">已激活插件快照</param>
    /// <param name="attributes">特性发现结果</param>
    private sealed class StubScanner(IReadOnlyList<FurionActivePluginSnapshot> plugins, IReadOnlyList<FurionPluginAttributedType> attributes) : IFurionPluginTypeScanner
    {
        /// <summary>
        /// 已激活插件快照
        /// </summary>
        public IReadOnlyList<FurionActivePluginSnapshot> Plugins { get; set; } = plugins;

        /// <summary>
        /// 特性发现结果
        /// </summary>
        public IReadOnlyList<FurionPluginAttributedType> Attributes { get; set; } = attributes;

        /// <summary>
        /// 特性扫描次数
        /// </summary>
        public int ScanCount { get; private set; }

        /// <inheritdoc />
        public IReadOnlyList<FurionActivePluginSnapshot> GetActivePluginAssemblies() => Plugins;

        /// <inheritdoc />
        public IReadOnlyList<string> ScanTypes(FurionPluginTypeScanRequest request) => [];

        /// <inheritdoc />
        public IReadOnlyList<FurionPluginAttributedType> ScanAttributedTypes(FurionPluginAttributeScanRequest request)
        {
            ScanCount++;
            return Attributes;
        }
    }

    /// <summary>
    /// 记录订阅并同步广播的事件总线
    /// </summary>
    private sealed class RecordingEventBus : TestEventBusBase
    {
        /// <summary>
        /// 已登记的处理器与事件类型
        /// </summary>
        private readonly List<(Type EventType, Func<object, CancellationToken, Task> Handler)> _handlers = [];

        /// <inheritdoc />
        public override IDisposable Subscribe<T>(Func<T, CancellationToken, Task> handler, string? ownerPluginId = null)
        {
            _handlers.Add((typeof(T), (payload, cancellationToken) => handler((T)payload, cancellationToken)));
            return new Subscription();
        }

        /// <inheritdoc />
        protected override IDisposable SubscribeCore<T>(Func<T, CancellationToken, Task> handler) => Subscribe(handler);

        /// <inheritdoc />
        public override async Task PublishAsync<T>(T payload, CancellationToken cancellationToken = default)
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
        public override Task PublishToAsync<T>(string pluginId, T payload, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("The test event bus does not support targeted publishing.");

        /// <summary>
        /// 不取消订阅的句柄
        /// </summary>
        private sealed class Subscription : IDisposable
        {
            /// <inheritdoc />
            public void Dispose()
            {
            }
        }
    }
}
