// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 检查事件处理器在后台执行体内还原发布方租户
/// </summary>
/// <remarks>
/// 投递用 ExecutionContext.SuppressFlow 隔离其余上下文，租户这一维在工作体内显式还原。
/// </remarks>
public sealed class FurionTenantEventTests
{
    /// <summary>
    /// 在某租户内发布事件，处理器内看到的当前租户等于发布租户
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
    /// 主机域发布事件时处理器不切换租户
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
