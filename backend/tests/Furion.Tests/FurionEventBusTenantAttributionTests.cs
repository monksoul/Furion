// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 事件订阅归属租户测试
/// </summary>
/// <remarks>
/// 自动发现的事件处理器属于宿主域，不能继承安装请求的临时租户。
/// 显式绑定租户的订阅只接收本租户的事件。
/// </remarks>
public sealed class FurionEventBusTenantAttributionTests
{
    /// <summary>
    /// 验证宿主域订阅接收所有租户的事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HostDomainSubscription_ReceivesEventsFromEveryTenant(CancellationToken cancellationToken)
    {
        var tenant = new FurionTenant();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, tenant);
        var received = 0;

        IDisposable subscription;
        using (tenant.Change(new FurionTenantIdentity("tenant-a")))
        {
            subscription = bus.SubscribeForPlugin<TenantProbeEvent>(
                (_, _) => { Interlocked.Increment(ref received); return Task.CompletedTask; },
                "probe",
                typeof(TenantProbeEvent).Assembly);
        }

        using (subscription)
        using (tenant.Change(new FurionTenantIdentity("tenant-b")))
        {
            await bus.PublishAsync(new TenantProbeEvent(1), cancellationToken);
        }

        await Assert.That(received).IsEqualTo(1);
    }

    /// <summary>
    /// 验证显式租户订阅只接收本租户的事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TenantSubscription_ReceivesOnlyItsOwnTenant(CancellationToken cancellationToken)
    {
        var tenant = new FurionTenant();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, tenant);
        var received = 0;

        using var subscription = bus.SubscribeForPlugin<TenantProbeEvent>(
            (_, _) => { Interlocked.Increment(ref received); return Task.CompletedTask; },
            "probe",
            typeof(TenantProbeEvent).Assembly,
            "tenant-a");

        using (tenant.Change(new FurionTenantIdentity("tenant-b")))
        {
            await bus.PublishAsync(new TenantProbeEvent(1), cancellationToken);
        }

        await Assert.That(received).IsEqualTo(0);

        using (tenant.Change(new FurionTenantIdentity("tenant-a")))
        {
            await bus.PublishAsync(new TenantProbeEvent(2), cancellationToken);
        }

        await Assert.That(received).IsEqualTo(1);
    }

    /// <summary>
    /// 租户归属测试的探测事件
    /// </summary>
    /// <param name="Value">序号</param>
    private sealed record TenantProbeEvent(int Value);
}
