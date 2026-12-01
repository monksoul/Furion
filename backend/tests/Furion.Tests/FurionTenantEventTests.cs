// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 事件处理器还原发布方租户的测试
/// </summary>
/// <remarks>
/// 投递时隔离其余上下文，只还原租户这一维。
/// </remarks>
public sealed class FurionTenantEventTests
{
    /// <summary>
    /// 验证处理器看到的当前租户等于发布租户
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Handler_SeesPublisherTenant(CancellationToken cancellationToken)
    {
        var tenant = new FurionTenant();
        FurionTenantIdentity? seen = null;
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, tenant);
        bus.Subscribe<MarkerEvent>((_, _) =>
        {
            seen = tenant.Current;
            return Task.CompletedTask;
        });

        using (tenant.Change(new FurionTenantIdentity("acme")))
        {
            await bus.PublishAsync(new MarkerEvent(), cancellationToken);
        }

        await Assert.That(seen).IsNotNull();
        await Assert.That(seen!.TenantId).IsEqualTo("acme");
    }

    /// <summary>
    /// 验证主机域发布时处理器不切换租户
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Handler_HostDomainLeavesTenantNull(CancellationToken cancellationToken)
    {
        var tenant = new FurionTenant();
        FurionTenantIdentity? seen = new FurionTenantIdentity("acme");
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, tenant);
        bus.Subscribe<MarkerEvent>((_, _) =>
        {
            seen = tenant.Current;
            return Task.CompletedTask;
        });

        await bus.PublishAsync(new MarkerEvent(), cancellationToken);

        await Assert.That(seen).IsNull();
    }

    /// <summary>
    /// 测试事件载荷
    /// </summary>
    private sealed record MarkerEvent;
}
