// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;

namespace Furion.Tests;

/// <summary>
/// 归属事件总线视图的作用域隔离测试
/// </summary>
/// <remarks>
/// 归属视图不传插件标识时只暴露本插件的投递统计与订阅清单。
/// 自报别的插件标识或别的租户标识时拒绝。
/// 宿主域只看到宿主域订阅，租户内只看到本租户订阅。
/// </remarks>
public sealed class FurionOwnedEventBusScopeTests
{
    /// <summary>
    /// 验证统计缺省只统计归属插件自身，自报别的插件被拒
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetDeliveryStatistics_DefaultScopesToOwner(CancellationToken cancellationToken)
    {
        var inner = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        inner.Subscribe<int>((_, _) => Task.CompletedTask, "other");
        var owned = new FurionOwnedEventBus(inner, "demo");
        owned.Subscribe<string>((_, _) => Task.CompletedTask);

        await owned.PublishAsync("hello", cancellationToken);

        var stats = owned.GetDeliveryStatistics();
        await Assert.That(stats.Handlers).IsEqualTo(1);
        await Assert.That(stats.Published).IsEqualTo(1);
        await Assert.That(stats.Delivered).IsEqualTo(1);

        var global = inner.GetDeliveryStatistics();
        await Assert.That(global.Handlers).IsEqualTo(2);

        await Assert.That(() => owned.GetDeliveryStatistics("other")).ThrowsExactly<FurionEventException>();
    }

    /// <summary>
    /// 验证订阅清单按归属插件过滤，自报别的插件被拒
    /// </summary>
    [Test]
    public async Task GetSubscriptions_DefaultScopesToOwner()
    {
        var inner = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        inner.Subscribe<int>((_, _) => Task.CompletedTask, "other");
        var owned = new FurionOwnedEventBus(inner, "demo");
        owned.Subscribe<string>((_, _) => Task.CompletedTask);

        var subscriptions = owned.GetSubscriptions();
        await Assert.That(subscriptions).HasSingleItem();
        await Assert.That(subscriptions[0].PluginId).IsEqualTo("demo");
        await Assert.That(subscriptions[0].EventType).IsEqualTo(typeof(string).FullName);

        await Assert.That(() => owned.GetSubscriptions(new FurionEventSubscriptionQuery { PluginId = "other" })).ThrowsExactly<FurionEventException>();

        var other = inner.GetSubscriptions(new FurionEventSubscriptionQuery { PluginId = "other" });
        await Assert.That(other).HasSingleItem();
        await Assert.That(other[0].PluginId).IsEqualTo("other");
    }

    /// <summary>
    /// 验证释放归属视图后移除订阅并拒绝再订阅
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Dispose_RemovesTrackedSubscriptions(CancellationToken cancellationToken)
    {
        var inner = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var owned = new FurionOwnedEventBus(inner, "demo");
        var received = 0;
        owned.Subscribe<string>((_, _) =>
        {
            received++;
            return Task.CompletedTask;
        });

        await inner.PublishAsync("before", cancellationToken);
        await Assert.That(received).IsEqualTo(1);

        owned.Dispose();

        await inner.PublishAsync("after", cancellationToken);
        await Assert.That(received).IsEqualTo(1);
        await Assert.That(owned.GetSubscriptions()).IsEmpty();
        await Assert.That(() => owned.Subscribe<string>((_, _) => Task.CompletedTask)).ThrowsExactly<ObjectDisposedException>();
    }

    /// <summary>
    /// 验证手工释放一个订阅后其余订阅继续接收事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisposeTrackedHandle_RemovesOnlyThatSubscription(CancellationToken cancellationToken)
    {
        var inner = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var owned = new FurionOwnedEventBus(inner, "demo");
        var first = 0;
        var second = 0;
        var handle = owned.Subscribe<string>((_, _) =>
        {
            first++;
            return Task.CompletedTask;
        });
        owned.Subscribe<string>((_, _) =>
        {
            second++;
            return Task.CompletedTask;
        });

        handle.Dispose();
        await inner.PublishAsync("once", cancellationToken);

        await Assert.That(first).IsEqualTo(0);
        await Assert.That(second).IsEqualTo(1);
        await Assert.That(owned.GetSubscriptions()).HasSingleItem();
    }

    /// <summary>
    /// 验证租户内定向发布拒绝伪造其他租户且允许本租户
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishToTarget_OtherTenant_IsDenied(CancellationToken cancellationToken)
    {
        var tenant = TestHelpers.Tenant();
        var inner = new FurionEventBus(NullLogger<FurionEventBus>.Instance, tenant);
        var owned = new FurionOwnedEventBus(inner, "demo", tenant);

        using (tenant.Change(new FurionTenantIdentity("acme")))
        {
            await Assert.That(async () => await
                owned.PublishToTargetAsync(new FurionEventTarget("other", "globex"), "payload", cancellationToken)).ThrowsExactly<FurionEventException>();

            await owned.PublishToTargetAsync(new FurionEventTarget("other", "acme"), "payload", cancellationToken);
        }
    }

    /// <summary>
    /// 验证宿主域定向发布租户被拒，定向到无租户目标仍允许
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PublishToTarget_HostDomain_TenantIsDenied(CancellationToken cancellationToken)
    {
        var tenant = TestHelpers.Tenant();
        var inner = new FurionEventBus(NullLogger<FurionEventBus>.Instance, tenant);
        var owned = new FurionOwnedEventBus(inner, "demo", tenant);

        await Assert.That(async () => await
            owned.PublishToTargetAsync(new FurionEventTarget("other", "acme"), "payload", cancellationToken)).ThrowsExactly<FurionEventException>();

        await owned.PublishToTargetAsync(new FurionEventTarget("other"), "payload", cancellationToken);
    }

    /// <summary>
    /// 验证订阅清单只返回当前租户的订阅，自报别的租户被拒
    /// </summary>
    [Test]
    public async Task GetSubscriptions_CurrentTenant_OnlyReturnsOwnTenant()
    {
        var tenant = TestHelpers.Tenant();
        var inner = new FurionEventBus(NullLogger<FurionEventBus>.Instance, tenant);
        using (tenant.Change(new FurionTenantIdentity("acme")))
        {
            inner.Subscribe<string>((_, _) => Task.CompletedTask, "demo");
        }

        using (tenant.Change(new FurionTenantIdentity("globex")))
        {
            inner.Subscribe<int>((_, _) => Task.CompletedTask, "demo");
        }

        inner.Subscribe<long>((_, _) => Task.CompletedTask, "demo");
        var owned = new FurionOwnedEventBus(inner, "demo", tenant);

        using (tenant.Change(new FurionTenantIdentity("acme")))
        {
            var subscriptions = owned.GetSubscriptions();
            await Assert.That(subscriptions).HasSingleItem();
            await Assert.That(subscriptions[0].EventType).IsEqualTo(typeof(string).FullName);
            await Assert.That(() => owned.GetSubscriptions(new FurionEventSubscriptionQuery { TenantId = "globex" })).ThrowsExactly<FurionEventException>();
        }

        var hostDomain = owned.GetSubscriptions();
        await Assert.That(hostDomain).HasSingleItem();
        await Assert.That(hostDomain[0].EventType).IsEqualTo(typeof(long).FullName);
    }

    /// <summary>
    /// 验证归属视图经接口重载把归属传给自定义总线
    /// </summary>
    [Test]
    public async Task Subscribe_CustomBus_PassesOwnerThroughInterface()
    {
        var bus = new RecordingEventBus();
        var owned = new FurionOwnedEventBus(bus, "demo");

        owned.Subscribe<int>((_, _) => Task.CompletedTask);

        await Assert.That(bus.OwnerPluginId).IsEqualTo("demo");
    }

    /// <summary>
    /// 记录显式归属的假事件总线
    /// </summary>
    private sealed class RecordingEventBus : TestEventBusBase
    {
        /// <summary>
        /// 最近一次订阅的归属插件标识
        /// </summary>
        public string? OwnerPluginId { get; private set; }

        /// <inheritdoc />
        public override IDisposable Subscribe<T>(Func<T, CancellationToken, Task> handler, string? ownerPluginId = null)
        {
            OwnerPluginId = ownerPluginId;
            return new NoopDisposable();
        }

        /// <inheritdoc />
        protected override IDisposable SubscribeCore<T>(Func<T, CancellationToken, Task> handler) => new NoopDisposable();

        /// <inheritdoc />
        public override Task PublishAsync<T>(T payload, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public override Task PublishToAsync<T>(string pluginId, T payload, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <summary>
        /// 空句柄
        /// </summary>
        private sealed class NoopDisposable : IDisposable
        {
            /// <inheritdoc />
            public void Dispose()
            {
            }
        }
    }
}
