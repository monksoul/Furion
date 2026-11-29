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
    /// 插件边界上的框架异常保留框架固定码，不加插件前缀
    /// </summary>
    /// <remarks>
    /// 框架异常类型来自 Furion 程序集，码由大脑定义。给它加插件前缀会把框架码误记成插件私有码。
    /// 插件自己定义的异常类型才按边界归属拼码。
    /// </remarks>
    [Test]
    public async Task Resolve_PluginBoundary_FrameworkException_KeepsFrameworkCode()
    {
        var exception = new FurionTenantException("invalid tenant");

        await Assert.That(FurionErrorCodes.Resolve("demo", exception)).IsEqualTo("tenant.invalid");
    }

    /// <summary>
    /// 插件边界上的插件自定义异常按插件归属拼码
    /// </summary>
    [Test]
    public async Task Resolve_PluginBoundary_PluginDefinedException_GetsPluginPrefix()
    {
        var exception = new PluginDefinedException("orders_conflict");

        await Assert.That(FurionErrorCodes.Resolve("demo", exception)).IsEqualTo("demo.orders_conflict");
    }

    /// <summary>
    /// 大脑自身边界保留框架固定码
    /// </summary>
    [Test]
    public async Task Resolve_HostBoundary_KeepsFrameworkCode()
    {
        var exception = new FurionTenantException("invalid tenant");

        await Assert.That(FurionErrorCodes.Resolve(null, exception)).IsEqualTo("tenant.invalid");
    }

    /// <summary>
    /// 异常自带归属插件时以自带归属为准，不被边界归属覆盖
    /// </summary>
    /// <remarks>
    /// 跨插件调用里异常可能穿过多个边界，只有抛出方知道谁真正拥有这个码。
    /// </remarks>
    [Test]
    public async Task Resolve_ExceptionCarriesOwner_OwnerWinsOverBoundary()
    {
        var exception = new AttributedException("tenant.invalid", "owner");

        await Assert.That(FurionErrorCodes.Resolve("demo", exception)).IsEqualTo("owner.tenant.invalid");
    }

    /// <summary>
    /// 测试程序集里定义的插件异常，模拟插件私有异常类型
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
