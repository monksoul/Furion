// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules.Activation;
using Furion.Plugins.Manifest;
using Furion.Web;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.Extensions.Primitives;

namespace Furion.Tests;

/// <summary>
/// 插件作用域响应位置头改写测试
/// </summary>
/// <remarks>
/// 插件按根视角写本地地址，边界补插件前缀。
/// 外部绝对地址保持原样。
/// 协议相对地址按本地路径收敛为站内路径，不跳出站点。
/// 宿主请求基址参与拼接且不重复前置。
/// </remarks>
public sealed class FurionPluginScopedLocationTests
{
    /// <summary>
    /// 验证反斜杠协议相对地址被收敛为站内路径
    /// </summary>
    /// <param name="location">插件写出的位置头</param>
    [Test]
    [Arguments("/\\evil.com/x")]
    [Arguments("\\\\evil.com/x")]
    [Arguments("\\evil.com/x")]
    public async Task BackslashProtocolRelativeLocation_IsNeutralized(string location)
    {
        var context = CreateContext();
        context.Response.Headers.Location = location;

        FurionPluginScopedLocationMiddleware.RewriteLocation(context, CreateMetadata(FurionPluginMountSlot.Root));

        var rewritten = context.Response.Headers.Location.ToString();
        await Assert.That(new Uri(new Uri("http://host:8080/page"), rewritten).Host).IsEqualTo("host")
            .Because("a backslash protocol-relative location must be neutralized into a local path and never leave the site.");
    }

    /// <summary>
    /// 验证普通插件槽下反斜杠协议相对地址被收进插件作用域
    /// </summary>
    /// <param name="location">插件写出的位置头</param>
    [Test]
    [Arguments("/\\evil.com/x")]
    [Arguments("\\\\evil.com/x")]
    [Arguments("\\evil.com/x")]
    public async Task BackslashProtocolRelativeLocation_PluginSlot_IsScoped(string location)
    {
        var context = CreateContext();
        context.Response.Headers.Location = location;

        FurionPluginScopedLocationMiddleware.RewriteLocation(context, CreatePluginMetadata());

        var rewritten = context.Response.Headers.Location.ToString();
        await Assert.That(rewritten).IsEqualTo("/furion/acs-orders/evil.com/x");
        await Assert.That(new Uri(new Uri("http://host:8080/page"), rewritten).Host).IsEqualTo("host");
    }

    /// <summary>
    /// 验证本地地址按插件作用域改写
    /// </summary>
    /// <param name="location">插件写出的位置头</param>
    /// <param name="expected">改写后的位置头</param>
    [Test]
    [Arguments("/account", "/furion/acs-orders/account")]
    [Arguments("~/orders/42?tab=items#detail", "/furion/acs-orders/orders/42?tab=items#detail")]
    [Arguments("/furion/acs-orders/account", "/furion/acs-orders/account")]
    public async Task LocalLocation_IsScopedToPluginSlot(string location, string expected)
    {
        var context = CreateContext();
        context.Response.Headers.Location = location;

        FurionPluginScopedLocationMiddleware.RewriteLocation(context, CreatePluginMetadata());

        await Assert.That(context.Response.Headers.Location.ToString()).IsEqualTo(expected);
    }

    /// <summary>
    /// 验证外部绝对地址保留、协议相对地址被收敛
    /// </summary>
    [Test]
    public async Task ExternalLocation_Preserved_ProtocolRelativeLocation_Neutralized()
    {
        var context = CreateContext();
        context.Response.Headers.Location = new StringValues(["https://example.com/x", "//cdn.example.com/y"]);

        FurionPluginScopedLocationMiddleware.RewriteLocation(context, CreatePluginMetadata());

        await Assert.That(context.Response.Headers.Location.ToString()).IsEqualTo("https://example.com/x,/furion/acs-orders/cdn.example.com/y")
            .Because("a protocol-relative location must be neutralized into a local path and never leave the site");
    }

    /// <summary>
    /// 验证宿主请求基址参与拼接且不重复前置
    /// </summary>
    [Test]
    public async Task PathBase_IsPrependedOnce()
    {
        var scoped = CreateContext();
        scoped.Request.PathBase = "/app";
        scoped.Response.Headers.Location = "/account";

        FurionPluginScopedLocationMiddleware.RewriteLocation(scoped, CreatePluginMetadata());

        await Assert.That(scoped.Response.Headers.Location.ToString()).IsEqualTo("/app/furion/acs-orders/account");

        var alreadyScoped = CreateContext();
        alreadyScoped.Request.PathBase = "/app";
        alreadyScoped.Response.Headers.Location = "/app/furion/acs-orders/account";

        FurionPluginScopedLocationMiddleware.RewriteLocation(alreadyScoped, CreatePluginMetadata());

        await Assert.That(alreadyScoped.Response.Headers.Location.ToString()).IsEqualTo("/app/furion/acs-orders/account");
    }

    /// <summary>
    /// 验证根前端与管理槽的位置头按各自槽位拼接
    /// </summary>
    [Test]
    public async Task RootAndAdminMounts_UseTheirOwnSlot()
    {
        var root = CreateContext();
        root.Request.PathBase = "/app";
        root.Response.Headers.Location = "/settings";
        FurionPluginScopedLocationMiddleware.RewriteLocation(root, CreateMetadata(FurionPluginMountSlot.Root));

        var admin = CreateContext();
        admin.Response.Headers.Location = "/login";
        FurionPluginScopedLocationMiddleware.RewriteLocation(admin, CreateMetadata(FurionPluginMountSlot.Admin));

        await Assert.That(root.Response.Headers.Location.ToString()).IsEqualTo("/app/settings");
        await Assert.That(admin.Response.Headers.Location.ToString()).IsEqualTo("/furion/login");
    }

    /// <summary>
    /// 验证没有端点时也能按插件中间件前缀改写位置头
    /// </summary>
    [Test]
    public async Task LocationWithoutEndpoint_UsesPluginMiddlewarePrefix()
    {
        var table = new FurionPluginPipelineTable();
        table.Set("acs-orders", FurionPluginMountSlot.Plugin, FurionDefaults.RoutePrefix, [static _ => static context => { context.Response.Headers.Location = "/account"; return Task.CompletedTask; }]);
        var context = CreateContext();
        context.Request.Path = "/furion/acs-orders/middleware-missing";
        context.Response.Headers.Location = "/account";

        await Assert.That(table.TryResolve(context.Request.Path, out var entry)).IsTrue();
        var metadata = new FurionPluginEndpointMetadata(entry!.PluginId, PrefixBody: entry.Prefix.TrimStart('/'));
        FurionPluginScopedLocationMiddleware.RewriteLocation(context, metadata);

        await Assert.That(context.Response.Headers.Location.ToString()).IsEqualTo("/furion/acs-orders/account");
    }

    /// <summary>
    /// 验证自定义路由前缀下跨插件边界地址使用配置前缀
    /// </summary>
    [Test]
    public async Task CustomRoutePrefix_BoundaryLocation_UsesConfiguredPrefix()
    {
        var table = new FurionPluginPipelineTable();
        table.Set("acs-orders", FurionPluginMountSlot.Plugin, "custom-prefix", []);
        var context = CreateContext();
        context.Request.Path = "/custom-prefix/acs-orders/redirect";
        context.Response.Headers.Location = FurionLinkBoundary.Plugin("other-plugin", "/users");

        await Assert.That(table.TryResolve(context.Request.Path, out var entry)).IsTrue();
        var metadata = FurionPluginScopedLocationMiddleware.CreateMetadata(entry!);
        FurionPluginScopedLocationMiddleware.RewriteLocation(context, metadata);

        await Assert.That(context.Response.Headers.Location.ToString()).IsEqualTo("/custom-prefix/other-plugin/users")
            .Because("the cross-plugin boundary link must use the configured route prefix, not the default /furion.");
    }

    /// <summary>
    /// 验证前缀匹配稳态不产生分配
    /// </summary>
    /// <remarks>
    /// 稳态下重复匹配同一批路径的分配字节数为 0。
    /// </remarks>
    [Test]
    public async Task TryResolve_SteadyState_DoesNotAllocate()
    {
        var table = new FurionPluginPipelineTable();
        table.Set("acs-orders", FurionPluginMountSlot.Plugin, "furion", []);

        for (var index = 0; index < 64; index++)
        {
            _ = table.TryResolve(new PathString("/furion/acs-orders/orders/42?x=1"), out _);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 256; index++)
        {
            _ = table.TryResolve(new PathString("/furion/acs-orders/orders/42?x=1"), out _);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsEqualTo(0);
    }

    /// <summary>
    /// 验证未声明边界的插件 Cookie 根路径收进插件作用域
    /// </summary>
    [Test]
    public async Task Cookies_PluginEndpoint_RootPath_IsScopedToPluginPrefix()
    {
        var context = CreateContext();
        context.Request.PathBase = "/app";
        context.Response.Headers.SetCookie = "session=abc; Path=/; HttpOnly";

        FurionPluginScopedLocationMiddleware.RewriteCookies(context, CreatePluginMetadata());

        await Assert.That(context.Response.Headers.SetCookie.ToString()).IsEqualTo("session=abc;Path=/app/furion/acs-orders; HttpOnly");
    }

    /// <summary>
    /// 验证未声明边界的插件 Cookie 本地绝对路径收进插件作用域
    /// </summary>
    [Test]
    public async Task Cookies_PluginEndpoint_AbsoluteLocalPath_IsScopedToPluginPrefix()
    {
        var context = CreateContext();
        context.Response.Headers.SetCookie = "theme=dark; Path=/account; HttpOnly";

        FurionPluginScopedLocationMiddleware.RewriteCookies(context, CreatePluginMetadata());

        await Assert.That(context.Response.Headers.SetCookie.ToString()).IsEqualTo("theme=dark;Path=/furion/acs-orders/account; HttpOnly");
    }

    /// <summary>
    /// 验证已经落在插件作用域内的 Cookie 路径不重复前置
    /// </summary>
    [Test]
    public async Task Cookies_PluginEndpoint_AlreadyScopedPath_IsIdempotent()
    {
        var context = CreateContext();
        context.Response.Headers.SetCookie = "session=abc; Path=/furion/acs-orders/account";

        FurionPluginScopedLocationMiddleware.RewriteCookies(context, CreatePluginMetadata());

        await Assert.That(context.Response.Headers.SetCookie.ToString()).IsEqualTo("session=abc; Path=/furion/acs-orders/account");
    }

    /// <summary>
    /// 验证 <c>__Host-</c> 前缀 Cookie 的根路径保持原样
    /// </summary>
    [Test]
    public async Task Cookies_PluginEndpoint_HostPrefixedCookie_IsNotRewritten()
    {
        var context = CreateContext();
        context.Response.Headers.SetCookie = "__Host-session=abc; Path=/; Secure";

        FurionPluginScopedLocationMiddleware.RewriteCookies(context, CreatePluginMetadata());

        await Assert.That(context.Response.Headers.SetCookie.ToString()).IsEqualTo("__Host-session=abc; Path=/; Secure");
    }

    /// <summary>
    /// 验证管理槽 Cookie 根路径收进统一路由前缀
    /// </summary>
    [Test]
    public async Task Cookies_AdminMount_RootPath_IsScopedToRoutePrefix()
    {
        var context = CreateContext();
        context.Response.Headers.SetCookie = "sandbox=abc; Path=/";

        FurionPluginScopedLocationMiddleware.RewriteCookies(context, CreateMetadata(FurionPluginMountSlot.Admin));

        await Assert.That(context.Response.Headers.SetCookie.ToString()).IsEqualTo("sandbox=abc;Path=/furion");
    }

    /// <summary>
    /// 验证根槽插件的 Cookie 保持原样
    /// </summary>
    [Test]
    public async Task Cookies_RootMount_LeavesPathUnchanged()
    {
        var context = CreateContext();
        context.Response.Headers.SetCookie = "session=abc; Path=/";

        FurionPluginScopedLocationMiddleware.RewriteCookies(context, CreateMetadata(FurionPluginMountSlot.Root));

        await Assert.That(context.Response.Headers.SetCookie.ToString()).IsEqualTo("session=abc; Path=/");
    }

    /// <summary>
    /// 验证根槽插件的宿主根边界 Cookie 被还原并移除 Domain
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Cookies_RootMount_HostRootBoundary_IsRewritten(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var context = CreateContext();
        context.Request.PathBase = "/app";
        context.Response.Headers.SetCookie = "session=abc; Path=" + FurionLinkBoundary.HostRoot("/login") + "; Domain=example.com; HttpOnly";

        FurionPluginScopedLocationMiddleware.RewriteCookies(context, CreateMetadata(FurionPluginMountSlot.Root));

        var cookie = context.Response.Headers.SetCookie.ToString();
        await Assert.That(cookie).IsEqualTo("session=abc;Path=/app/login; HttpOnly");
        await Assert.That(cookie).DoesNotContain(FurionLinkBoundary.HostRootScheme);
        await Assert.That(cookie).DoesNotContain("Domain=");
    }

    /// <summary>
    /// 创建默认请求上下文
    /// </summary>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext CreateContext() => new();

    /// <summary>
    /// 创建普通插件端点归属信息
    /// </summary>
    /// <returns>端点归属信息</returns>
    private static FurionPluginEndpointMetadata CreatePluginMetadata() => CreateMetadata(FurionPluginMountSlot.Plugin);

    /// <summary>
    /// 按挂载槽位创建端点归属信息
    /// </summary>
    /// <param name="mount">挂载槽位</param>
    /// <returns>端点归属信息</returns>
    private static FurionPluginEndpointMetadata CreateMetadata(FurionPluginMountSlot mount) =>
        new("acs-orders", Mount: mount, PrefixBody: mount.GetPrefixBody("acs-orders", FurionDefaults.RoutePrefix));
}
