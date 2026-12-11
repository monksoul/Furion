// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 错误码归属测试
/// </summary>
public sealed class FurionErrorCodeAttributionTests
{
    /// <summary>
    /// 验证插件边界上的框架异常保持框架固定码
    /// </summary>
    [Test]
    public async Task Resolve_PluginBoundary_FrameworkException_KeepsFrameworkCode()
    {
        var exception = new FurionTenantException("invalid tenant");

        await Assert.That(FurionErrorCodes.Resolve("demo", exception)).IsEqualTo("tenant.invalid");
    }

    /// <summary>
    /// 验证插件自定义异常按插件归属拼码
    /// </summary>
    [Test]
    public async Task Resolve_PluginBoundary_PluginDefinedException_GetsPluginPrefix()
    {
        var exception = new PluginDefinedException("orders_conflict");

        await Assert.That(FurionErrorCodes.Resolve("demo", exception)).IsEqualTo("demo.orders_conflict");
    }

    /// <summary>
    /// 验证大脑边界保留框架固定码
    /// </summary>
    [Test]
    public async Task Resolve_HostBoundary_KeepsFrameworkCode()
    {
        var exception = new FurionTenantException("invalid tenant");

        await Assert.That(FurionErrorCodes.Resolve(null, exception)).IsEqualTo("tenant.invalid");
    }

    /// <summary>
    /// 验证异常自带归属时以自带归属为准
    /// </summary>
    [Test]
    public async Task Resolve_ExceptionCarriesOwner_OwnerWinsOverBoundary()
    {
        var exception = new AttributedException("tenant.invalid", "owner");

        await Assert.That(FurionErrorCodes.Resolve("demo", exception)).IsEqualTo("owner.tenant.invalid");
    }

    /// <summary>
    /// 验证非法归属回退到无前缀短码而不抛错
    /// </summary>
    [Test]
    public async Task Resolve_InvalidSourcePluginId_FallsBackToShortCode()
    {
        var invalidOwner = new AttributedException("tenant.invalid", "bad id/with spaces");
        var invalidBoundary = new PluginDefinedException("orders_conflict");

        await Assert.That(FurionErrorCodes.Resolve("demo", invalidOwner)).IsEqualTo("tenant.invalid");
        await Assert.That(FurionErrorCodes.Resolve("bad id/with spaces", invalidBoundary)).IsEqualTo("orders_conflict");
    }

    /// <summary>
    /// 插件自定义的测试异常类型
    /// </summary>
    /// <param name="code">业务短码</param>
    private sealed class PluginDefinedException(string code)
        : FurionException(code, "plugin defined", null);

    /// <summary>
    /// 带归属插件标识的测试异常
    /// </summary>
    /// <param name="code">业务短码</param>
    /// <param name="sourcePluginId">抛出方插件标识</param>
    private sealed class AttributedException(string code, string? sourcePluginId)
        : FurionException(code, "attributed", null, sourcePluginId);
}
