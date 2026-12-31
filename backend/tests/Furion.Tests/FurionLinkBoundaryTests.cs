// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.Net.Http.Headers;

namespace Furion.Tests;

/// <summary>
/// 插件出站链接边界的测试
/// </summary>
/// <remarks>
/// 插件默认只写根视角路径。
/// 显式宿主根与跨插件链接经标记还原。
/// 只覆盖 <c>Location</c> 与 <c>Cookie</c> 两个响应通道。
/// </remarks>
public sealed class FurionLinkBoundaryTests
{
    /// <summary>
    /// 验证宿主根标记还原为宿主根路径并保留基址
    /// </summary>
    [Test]
    public async Task HostRootMarker_RewritesToHostRootWithPathBase()
    {
        var context = CreateContext();
        context.Response.Headers.Location = FurionLinkBoundary.HostRoot("/health");

        FurionPluginScopedLocationMiddleware.RewriteLocation(context, Metadata());

        await Assert.That(context.Response.Headers.Location.ToString()).IsEqualTo("/host/health");
    }

    /// <summary>
    /// 验证跨插件标记统一按插件标识规则拒绝非法标识
    /// </summary>
    [Test]
    public async Task Plugin_InvalidId_Throws()
    {
        foreach (var invalid in new[] { "", " ", "Demo", "demo_plugin", "-demo", "demo-", "demo--x", "con", new string('a', 129) })
        {
            await Assert.That(() => FurionLinkBoundary.Plugin(invalid, "/users")).ThrowsExactly<ArgumentException>();
        }

        await Assert.That(FurionLinkBoundary.Plugin("demo-2", "/users")).IsEqualTo("furion-plugin:demo-2:/users");
    }

    /// <summary>
    /// 验证跨插件标记还原为目标插件槽位地址
    /// </summary>
    [Test]
    public async Task PluginMarker_RewritesToTargetPluginPrefix()
    {
        var context = CreateContext();
        context.Response.Headers.Location = FurionLinkBoundary.Plugin("other", "/users");

        FurionPluginScopedLocationMiddleware.RewriteLocation(context, Metadata());

        await Assert.That(context.Response.Headers.Location.ToString()).IsEqualTo("/host/furion/other/users");
    }

    /// <summary>
    /// 验证普通根视角路径仍按当前插件槽位补前缀
    /// </summary>
    [Test]
    public async Task PlainRootRelativePath_StillScopesToCurrentPlugin()
    {
        var context = CreateContext();
        context.Response.Headers.Location = "/users";

        FurionPluginScopedLocationMiddleware.RewriteLocation(context, Metadata());

        await Assert.That(context.Response.Headers.Location.ToString()).IsEqualTo("/host/furion/demo/users");
    }

    /// <summary>
    /// 验证未声明边界的 Cookie 路径收进插件作用域
    /// </summary>
    [Test]
    public async Task CookiePath_WithoutBoundaryMarker_IsScopedToPlugin()
    {
        var context = CreateContext();
        context.Response.Headers.SetCookie = "sid=abc; Path=/; HttpOnly";

        FurionPluginScopedLocationMiddleware.RewriteCookies(context, Metadata());

        await Assert.That(context.Response.Headers[HeaderNames.SetCookie].ToString()).IsEqualTo("sid=abc;Path=/host/furion/demo; HttpOnly");
    }

    /// <summary>
    /// 验证共享基址前缀的 Cookie 路径仍补插件作用域
    /// </summary>
    [Test]
    public async Task CookiePath_OnlySharesPathBasePrefix_StillScopedToPlugin()
    {
        var context = CreateContext();
        context.Response.Headers.SetCookie = "sid=abc; Path=/hostile; HttpOnly";

        FurionPluginScopedLocationMiddleware.RewriteCookies(context, Metadata());

        await Assert.That(context.Response.Headers[HeaderNames.SetCookie].ToString()).IsEqualTo("sid=abc;Path=/host/furion/demo/hostile; HttpOnly");
    }

    /// <summary>
    /// 创建带宿主基址的响应上下文
    /// </summary>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext();
        context.Request.PathBase = "/host";
        return context;
    }

    /// <summary>
    /// 创建普通插件槽位的端点归属信息
    /// </summary>
    /// <returns>端点归属信息</returns>
    private static FurionPluginEndpointMetadata Metadata() =>
        new("demo", RoutePrefix: "/furion", PrefixBody: "furion/demo");
}
