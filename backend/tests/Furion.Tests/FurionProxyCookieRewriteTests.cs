// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;

namespace Furion.Tests;

/// <summary>
/// 外部进程反代 Set-Cookie 路径收敛测试
/// </summary>
/// <remarks>
/// 覆盖无 Path、Path 为根、Path 为其他绝对路径三类回写 Cookie 的收敛结果。
/// </remarks>
public sealed class FurionProxyCookieRewriteTests
{
    /// <summary>
    /// 验证畸形 Set-Cookie 不被改写
    /// </summary>
    /// <remarks>
    /// 两类畸形，一是属性没有值，整个 "Path" 会被当成路径拼成 "Path=插件前缀/Path"，
    /// 二是引号值里含分号与 "Path="，按分号切断引号内容会把引号内的路径误改。
    /// 两类都必须原样放行。
    /// </remarks>
    [Test]
    public async Task MalformedSetCookie_IsLeftIntact()
    {
        await Assert.That(FurionExternalProcessProxyMiddleware.RewriteCookiePath("Path", Prefix)).IsEqualTo("Path");
        await Assert.That(FurionExternalProcessProxyMiddleware.RewriteCookiePath("session=abc; Path; HttpOnly", Prefix)).IsEqualTo("session=abc; Path; HttpOnly");

        var quoted = FurionExternalProcessProxyMiddleware.RewriteCookiePath("name=\"a; Path=/evil\"; Path=/api", Prefix);

        await Assert.That(quoted).Contains("name=\"a; Path=/evil\"");
        await Assert.That(quoted).Contains("Path=" + Prefix + "/api");
    }

    /// <summary>
    /// 插件公开前缀
    /// </summary>
    private const string Prefix = "/furion/myservice";

    /// <summary>
    /// 验证根路径与大小写变体都收敛到前缀
    /// </summary>
    /// <param name="cookie">回写 Set-Cookie 值</param>
    [Test]
    [Arguments("session=abc; Path=/; HttpOnly")]
    [Arguments("session=abc; path=/; HttpOnly")]
    public async Task Cookie_RootPath_ConvergesToPrefix(string cookie)
    {
        var result = FurionExternalProcessProxyMiddleware.RewriteCookiePath(cookie, Prefix);

        await Assert.That(result).Contains("Path=" + Prefix);
        await Assert.That(result).DoesNotContain("Path=/;");
    }

    /// <summary>
    /// 验证根槽空前缀下非根 Cookie 路径收敛到根
    /// </summary>
    [Test]
    public async Task Cookie_RootSlot_NonRootPath_ConvergesToRoot()
    {
        await Assert.That(FurionExternalProcessProxyMiddleware.RewriteCookiePath("session=abc; Path=/app; HttpOnly", string.Empty)).IsEqualTo("session=abc;Path=/; HttpOnly");
        await Assert.That(FurionExternalProcessProxyMiddleware.RewriteCookiePath("session=abc", string.Empty)).IsEqualTo("session=abc; Path=/");
    }

    /// <summary>
    /// 验证未声明 Path 时补上插件公开前缀
    /// </summary>
    /// <remarks>
    /// 浏览器对无 Path 属性的 Cookie 取请求地址的目录部分作为默认路径。
    /// 子进程按根视角签发 Cookie 时，默认路径可能落在插件槽外，必须在响应里显式收敛。
    /// </remarks>
    [Test]
    public async Task SetCookieWithoutPath_GainsPluginPrefix()
    {
        var result = FurionExternalProcessProxyMiddleware.RewriteCookiePath("session=abc", Prefix);

        await Assert.That(result).IsEqualTo("session=abc; Path=" + Prefix);

        var withFlags = FurionExternalProcessProxyMiddleware.RewriteCookiePath("session=abc; Secure; HttpOnly", Prefix);

        await Assert.That(withFlags).IsEqualTo("session=abc; Secure; HttpOnly; Path=" + Prefix);

        var constrained = FurionExternalProcessProxyMiddleware.RewriteCookiePath("__Host-x=1; Path=/", Prefix);

        await Assert.That(constrained).IsEqualTo("__Host-x=1; Path=/");
    }

    /// <summary>
    /// 验证窄路径保留并只补插件前缀，不被抬宽到插件根
    /// </summary>
    [Test]
    public async Task Cookie_OtherPath_PrefixesWithoutWidening()
    {
        var result = FurionExternalProcessProxyMiddleware.RewriteCookiePath("session=abc; Path=/other; Secure", Prefix);

        await Assert.That(result).Contains("Path=" + Prefix + "/other");
        await Assert.That(result).Contains("Secure");
    }

    /// <summary>
    /// 验证只有按段边界命中插件前缀才保留原路径
    /// </summary>
    [Test]
    public async Task Cookie_PrefixWithoutSegmentBoundary_IsNarrowed()
    {
        var result = FurionExternalProcessProxyMiddleware.RewriteCookiePath("session=abc; Path=/furion/myservice-other; Secure", Prefix);

        await Assert.That(result).Contains("Path=" + Prefix);
        await Assert.That(result).DoesNotContain("Path=/furion/myservice-other").WithComparison(StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 验证子进程声明的 Domain 被移除，Cookie 不会带到宿主或其他插件
    /// </summary>
    [Test]
    public async Task Cookie_Domain_IsRemoved()
    {
        var result = FurionExternalProcessProxyMiddleware.RewriteCookiePath("session=abc; Domain=example.com; Path=/; Secure", Prefix);

        await Assert.That(result).DoesNotContain("Domain").WithComparison(StringComparison.OrdinalIgnoreCase);
        await Assert.That(result).Contains("Path=" + Prefix);
        await Assert.That(result).Contains("Secure");
    }
}
