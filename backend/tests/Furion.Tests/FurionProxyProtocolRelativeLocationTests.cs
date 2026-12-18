// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;

namespace Furion.Tests;

/// <summary>
/// 外部进程反代协议相对地址改写测试
/// </summary>
/// <remarks>
/// 覆盖协议相对地址补前缀、单斜杠本地路径补前缀与 http 或 https 出站地址透传。
/// </remarks>
public sealed class FurionProxyProtocolRelativeLocationTests
{
    /// <summary>
    /// 验证根槽空前缀下反斜杠协议相对地址被收敛为站内路径
    /// </summary>
    /// <param name="location">子进程返回的地址</param>
    [Test]
    [Arguments("/\\evil.com/x")]
    [Arguments("\\\\evil.com/x")]
    [Arguments("\\evil.com/x")]
    public async Task BackslashProtocolRelativeLocation_RootSlot_IsNeutralized(string location)
    {
        var result = FurionExternalProcessProxyMiddleware.RewriteLocation(location, string.Empty);
        var resolved = new Uri(new Uri("http://host:8080/page"), result);

        await Assert.That(result).IsEqualTo("/evil.com/x");
        await Assert.That(resolved.Host).IsEqualTo("host");
        await Assert.That(resolved.PathAndQuery).IsEqualTo("/evil.com/x");
    }

    /// <summary>
    /// 验证公开前缀下反斜杠协议相对地址被收敛并补前缀
    /// </summary>
    /// <param name="location">子进程返回的地址</param>
    [Test]
    [Arguments("/\\evil.com/x")]
    [Arguments("\\\\evil.com/x")]
    [Arguments("\\evil.com/x")]
    public async Task BackslashProtocolRelativeLocation_PrefixedSlot_IsNeutralized(string location)
    {
        var result = FurionExternalProcessProxyMiddleware.RewriteLocation(location, Prefix);

        await Assert.That(result).IsEqualTo(Prefix + "/evil.com/x");
    }

    /// <summary>
    /// 插件公开前缀
    /// </summary>
    private const string Prefix = "/furion/myservice";

    /// <summary>
    /// 验证协议相对地址不原样透传而是补前缀
    /// </summary>
    [Test]
    public async Task ProtocolRelativeLocation_IsPrefixedNotPassedThrough()
    {
        var result = FurionExternalProcessProxyMiddleware.RewriteLocation("//evil.com/x", Prefix);

        await Assert.That(result).StartsWith(Prefix);
        await Assert.That(result.StartsWith("//evil", StringComparison.Ordinal)).IsFalse();
    }

    /// <summary>
    /// 验证根槽空前缀下协议相对地址被收敛为站内路径
    /// </summary>
    /// <remarks>
    /// 断言以浏览器解析相对地址的结果为准。
    /// </remarks>
    [Test]
    public async Task ProtocolRelativeLocation_RootSlot_IsNeutralized()
    {
        var result = FurionExternalProcessProxyMiddleware.RewriteLocation("//evil.com/x", string.Empty);
        var resolved = new Uri(new Uri("http://host:8080/page"), result);

        await Assert.That(resolved.Host).IsEqualTo("host");
        await Assert.That(resolved.PathAndQuery).IsEqualTo("/evil.com/x");
        await Assert.That(result.StartsWith("//", StringComparison.Ordinal)).IsFalse();
    }

    /// <summary>
    /// 验证根槽空前缀下本地地址原样保留
    /// </summary>
    [Test]
    public async Task SlashLocalLocation_RootSlot_IsPassedThrough()
    {
        await Assert.That(FurionExternalProcessProxyMiddleware.RewriteLocation("/login", string.Empty)).IsEqualTo("/login");
    }

    /// <summary>
    /// 验证单斜杠本地路径补前缀
    /// </summary>
    [Test]
    public async Task SlashLocalLocation_IsPrefixed()
    {
        var result = FurionExternalProcessProxyMiddleware.RewriteLocation("/login", Prefix);

        await Assert.That(result).IsEqualTo(Prefix + "/login");
    }

    /// <summary>
    /// 验证绝对 http 或 https 出站地址原样透传
    /// </summary>
    /// <param name="location">子进程返回的地址</param>
    [Test]
    [Arguments("https://evil.com/x")]
    [Arguments("http://evil.com/x")]
    public async Task AbsoluteOutboundLocation_PassesThrough(string location)
    {
        await Assert.That(FurionExternalProcessProxyMiddleware.RewriteLocation(location, Prefix)).IsEqualTo(location);
    }

    /// <summary>
    /// 验证已带前缀的地址不重复补前缀
    /// </summary>
    [Test]
    public async Task AlreadyPrefixedLocation_PassesThrough()
    {
        var result = FurionExternalProcessProxyMiddleware.RewriteLocation(Prefix + "/home", Prefix);

        await Assert.That(result).IsEqualTo(Prefix + "/home");
    }
}
