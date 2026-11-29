// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;

namespace Furion.Tests;

/// <summary>
/// 插件安全拒绝审计指标测试
/// </summary>
/// <remarks>
/// 每个用例只在本进程内挂一个计数器监听器，用完即卸。
/// 只检查拒绝原因标签，不改变被测对象的状态。
/// </remarks>
public sealed class FurionSecurityAuditTests
{
    /// <summary>
    /// 安全拒绝计数器指标名
    /// </summary>
    private const string SecurityDeniedInstrument = "furion.security.denied";

    /// <summary>
    /// 验证自报他方插件标识被拒时记录归属越权指标
    /// </summary>
    [Test]
    public async Task EventBus_AttributionDenied_RecordsMetric()
    {
        var reasons = new List<string>();
        using var listener = TestHelpers.AttachCounterListener(SecurityDeniedInstrument, [], reasons);
        var bus = new FurionOwnedEventBus(new FurionEventBus(NullLogger<FurionEventBus>.Instance), "demo");

        await Assert.That(() => bus.GetDeliveryStatistics("other")).ThrowsExactly<FurionEventException>();

        await Assert.That(reasons.ToArray()).Contains("attribution");
    }

    /// <summary>
    /// 验证自报超出作用域的租户被拒时记录租户越权指标
    /// </summary>
    [Test]
    public async Task EventBus_TenantDenied_RecordsMetric()
    {
        var reasons = new List<string>();
        using var listener = TestHelpers.AttachCounterListener(SecurityDeniedInstrument, [], reasons);
        var bus = new FurionOwnedEventBus(new FurionEventBus(NullLogger<FurionEventBus>.Instance), "demo", TestHelpers.Tenant());

        await Assert.That(() => bus.GetSubscriptions(new FurionEventSubscriptionQuery { TenantId = "globex" })).ThrowsExactly<FurionEventException>();

        await Assert.That(reasons.ToArray()).Contains("tenant");
    }

    /// <summary>
    /// 验证插件铸造他方身份被拒时记录归属越权指标
    /// </summary>
    [Test]
    public async Task Identity_CrossPluginMinting_RecordsMetric()
    {
        var reasons = new List<string>();
        using var listener = TestHelpers.AttachCounterListener(SecurityDeniedInstrument, [], reasons);
        var self = new FurionPluginIdentitySelfProvider("demo", new NullIdentityProvider());

        await Assert.That(() => self.Get("other")).ThrowsExactly<FurionPluginIdentityAttributionException>();

        await Assert.That(reasons.ToArray()).Contains("attribution");
    }

    /// <summary>
    /// 恒返回空身份的假身份提供器
    /// </summary>
    /// <remarks>
    /// 配合自身份提供器验证插件越权铸造他方身份被拒。
    /// </remarks>
    private sealed class NullIdentityProvider : IFurionPluginIdentityProvider
    {
        /// <inheritdoc />
        public IFurionPluginIdentity Get(string pluginId) => null!;
    }
}
