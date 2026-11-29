// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Responses;

namespace Furion.Tests;

/// <summary>
/// 契约形状的测试集合
/// </summary>
/// <remarks>
/// 约束由编译期与运行期断言固定。
/// </remarks>
public sealed class FurionContractShapeTests
{
    /// <summary>
    /// 租户切换点同时是租户实现，编译器保证两者成对
    /// </summary>
    [Test]
    public async Task TenantScope_IsAlsoTenant() =>
        await Assert.That(typeof(IFurionTenant).IsAssignableFrom(typeof(IFurionTenantScope))).IsTrue().Because("A custom tenant that implements only the switching point but not the tenant contract makes tenant isolation fail silently.");

    /// <summary>
    /// 发现记录查询的条数上限在构造路径上必须为正数
    /// </summary>
    [Test]
    public async Task DiscoveryQuery_NonPositiveLimit_Throws() =>
        await Assert.That(() => new FurionDiscoveryQuery(limit: 0)).ThrowsExactly<ArgumentOutOfRangeException>();

    /// <summary>
    /// 发现记录查询的条数上限在对象初始化器路径上同样必须为正数
    /// </summary>
    [Test]
    public async Task DiscoveryQuery_NonPositiveLimitThroughInitializer_Throws() =>
        await Assert.That(() => new FurionDiscoveryQuery { Limit = -1 }).ThrowsExactly<ArgumentOutOfRangeException>();

    /// <summary>
    /// 看门狗超时查询的条数上限在构造路径上必须为正数
    /// </summary>
    [Test]
    public async Task WatchdogTimeoutQuery_NonPositiveLimit_Throws() =>
        await Assert.That(() => new FurionWatchdogTimeoutQuery(limit: 0)).ThrowsExactly<ArgumentOutOfRangeException>();

    /// <summary>
    /// 看门狗超时查询的条数上限在对象初始化器路径上同样必须为正数
    /// </summary>
    [Test]
    public async Task WatchdogTimeoutQuery_NonPositiveLimitThroughInitializer_Throws() =>
        await Assert.That(() => new FurionWatchdogTimeoutQuery { Limit = 0 }).ThrowsExactly<ArgumentOutOfRangeException>();

    /// <summary>
    /// 资源受限细节用状态码 403 与 409 表达
    /// </summary>
    [Test]
    public async Task ResourceDenial_CarriesStatusCode()
    {
        await Assert.That(FurionResourceDenial.Conflict("username").StatusCode).IsEqualTo(409);
        await Assert.That(FurionResourceDenial.Conflict("username").Field).IsEqualTo("username");
        await Assert.That(FurionResourceDenial.Forbidden("isEnabled").StatusCode).IsEqualTo(403);
        await Assert.That(FurionResourceDenial.Forbidden("x")).IsNotEqualTo(FurionResourceDenial.Conflict("x"));
    }

    /// <summary>
    /// 资源受限细节拒绝空字段名
    /// </summary>
    [Test]
    public async Task ResourceDenial_BlankField_Throws()
    {
        await Assert.That(() => FurionResourceDenial.Conflict(" ")).ThrowsExactly<ArgumentException>();
        await Assert.That(() => FurionResourceDenial.Forbidden(string.Empty)).ThrowsExactly<ArgumentException>();
    }
}
