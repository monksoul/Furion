// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;
using System.Security.Claims;

namespace Furion.Tests;

/// <summary>
/// 租户解析与请求管道的测试
/// </summary>
/// <remarks>
/// 默认解析器有声明、请求头与子域三种租户来源，每种来源都能关掉或换成自定义解析器。
/// 非法标识直接拒绝，不退回上一来源。
/// 租户只在当前请求内有效，不跨请求泄漏。
/// </remarks>
public sealed class FurionTenantResolutionTests
{
    /// <summary>
    /// 验证选项默认值对齐大脑默认常量
    /// </summary>
    [Test]
    public async Task Options_Defaults_MatchBrainDefaults()
    {
        var options = new FurionTenantOptions();

        await Assert.That(options.ClaimType).IsEqualTo(FurionDefaults.TenantClaimType);
        await Assert.That(options.HeaderName).IsNull();
        await Assert.That(options.EnableSubdomainResolution).IsFalse();
        await Assert.That(options.AllowUnauthenticatedHeader).IsFalse();
        var separator = FurionDefaults.TenantKeySeparator;
        await Assert.That(separator).IsEqualTo('@');
    }

    /// <summary>
    /// 验证默认关闭请求头来源时已认证请求也不会被租户头切走
    /// </summary>
    [Test]
    public async Task Resolver_HeaderSourceOffByDefault_IgnoresAuthenticatedHeader()
    {
        var context = CreateContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        context.Request.Headers["X-Furion-Tenant"] = "globex";

        await Assert.That(await ResolveAsync(new FurionTenantOptions(), context)).IsNull();
    }

    /// <summary>
    /// 验证无任何来源时返回空
    /// </summary>
    [Test]
    public async Task Resolver_NoSource_ReturnsNull()
    {
        var resolution = await ResolveAsync(new FurionTenantOptions());

        await Assert.That(resolution).IsNull();
    }

    /// <summary>
    /// 验证声明来源解析且优先于请求头
    /// </summary>
    [Test]
    public async Task Resolver_Claim_WinsOverHeader()
    {
        var context = CreateContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant_id", "acme")]));
        context.Request.Headers["X-Furion-Tenant"] = "globex";

        var resolution = await ResolveAsync(new FurionTenantOptions(), context);

        await Assert.That(resolution!.TenantId).IsEqualTo("acme");
    }

    /// <summary>
    /// 验证声明来源关闭与空白声明回退请求头
    /// </summary>
    [Test]
    public async Task Resolver_ClaimDisabledOrBlank_FallsThroughToHeader()
    {
        var closed = CreateContext();
        closed.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant_id", "acme")]));
        closed.Request.Headers["X-Furion-Tenant"] = "globex";

        await Assert.That((await ResolveAsync(new FurionTenantOptions { HeaderName = FurionDefaults.TenantHeaderName, ClaimType = " ", AllowUnauthenticatedHeader = true }, closed))!.TenantId).IsEqualTo("globex");

        var blank = CreateContext();
        blank.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant_id", "   ")]));
        blank.Request.Headers["X-Furion-Tenant"] = "globex";

        await Assert.That((await ResolveAsync(new FurionTenantOptions { HeaderName = FurionDefaults.TenantHeaderName, AllowUnauthenticatedHeader = true }, blank))!.TenantId).IsEqualTo("globex");
    }

    /// <summary>
    /// 验证请求头来源解析出租户
    /// </summary>
    [Test]
    public async Task Resolver_Header_Resolved()
    {
        var context = CreateContext();
        context.Request.Headers["X-Furion-Tenant"] = "globex";

        await Assert.That((await ResolveAsync(new FurionTenantOptions { HeaderName = FurionDefaults.TenantHeaderName, AllowUnauthenticatedHeader = true }, context))!.TenantId).IsEqualTo("globex");
    }

    /// <summary>
    /// 验证请求头来源关闭与空白请求头不解析
    /// </summary>
    [Test]
    public async Task Resolver_HeaderDisabledOrBlank_ReturnsNull()
    {
        var closed = CreateContext();
        closed.Request.Headers["X-Furion-Tenant"] = "globex";

        await Assert.That(await ResolveAsync(new FurionTenantOptions { HeaderName = " " }, closed)).IsNull();

        var blank = CreateContext();
        blank.Request.Headers["X-Furion-Tenant"] = "   ";

        await Assert.That(await ResolveAsync(new FurionTenantOptions(), blank)).IsNull();

        var empty = CreateContext();
        empty.Request.Headers["X-Furion-Tenant"] = string.Empty;

        await Assert.That(await ResolveAsync(new FurionTenantOptions(), empty)).IsNull();
    }

    /// <summary>
    /// 验证子域来源解析与非法主机名拒绝
    /// </summary>
    /// <param name="host">主机名</param>
    /// <param name="expected">期望租户</param>
    [Test]
    [Arguments("acme.example.com", "acme")]
    [Arguments("example.com", null)]
    [Arguments("localhost", null)]
    [Arguments("127.0.0.1", null)]
    [Arguments("", null)]
    public async Task Resolver_Subdomain_ResolvesLeftmostLabel(string host, string? expected)
    {
        var context = CreateContext();
        context.Request.Host = new HostString(host);

        var resolution = await ResolveAsync(new FurionTenantOptions { EnableSubdomainResolution = true }, context);

        await Assert.That(resolution?.TenantId).IsEqualTo(expected);
    }

    /// <summary>
    /// 验证子域来源关闭时不解析
    /// </summary>
    [Test]
    public async Task Resolver_SubdomainDisabled_ReturnsNull()
    {
        var context = CreateContext();
        context.Request.Host = new HostString("acme.example.com");

        await Assert.That(await ResolveAsync(new FurionTenantOptions(), context)).IsNull();
    }

    /// <summary>
    /// 验证非法显式来源抛出稳定错误码而不降级
    /// </summary>
    [Test]
    public async Task Resolver_IllegalHeader_ThrowsInsteadOfFallingBack()
    {
        var context = CreateContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        context.Request.Headers["X-Furion-Tenant"] = "acme/corp";

        var exception = (await Assert.That(() => ResolveAsync(new FurionTenantOptions { HeaderName = FurionDefaults.TenantHeaderName }, context).AsTask()).ThrowsExactly<FurionTenantException>())!;

        await Assert.That(exception.Code).IsEqualTo("tenant.invalid");
    }

    /// <summary>
    /// 验证解析器构造与解析空参数抛异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Resolver_NullArguments_Throw(CancellationToken cancellationToken)
    {
        await Assert.That((await Assert.That(() => new FurionDefaultTenantResolver(null!)).ThrowsExactly<ArgumentNullException>())!.ParamName).IsEqualTo("options");

        var resolver = new FurionDefaultTenantResolver(Options.Create(new FurionTenantOptions()));
        await Assert.That(() => resolver.ResolveAsync(null!, cancellationToken).AsTask()).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证中间件无租户时零改写直通
    /// </summary>
    [Test]
    public async Task Middleware_NoTenant_PassesThrough()
    {
        var context = CreateContext();
        var tenant = new FurionTenant();
        var nextCalled = false;

        await CreateMiddleware(tenant, _ => { nextCalled = true; return Task.CompletedTask; }).InvokeAsync(context);

        await Assert.That(nextCalled).IsTrue();
        await Assert.That(context.GetFurionTenant()).IsNull();
        await Assert.That(tenant.Current).IsNull();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
    }

    /// <summary>
    /// 验证中间件解析成功时写入特性与上下文
    /// </summary>
    [Test]
    public async Task Middleware_Tenant_SetsFeatureAndAmbient()
    {
        var context = CreateContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        context.Request.Headers["X-Furion-Tenant"] = "acme";
        var tenant = new FurionTenant();
        string? observed = null;

        await CreateMiddleware(tenant, _ =>
        {
            observed = tenant.TenantId;
            return Task.CompletedTask;
        }).InvokeAsync(context);

        await Assert.That(observed).IsEqualTo("acme");
        await Assert.That(context.GetFurionTenant()!.TenantId).IsEqualTo("acme");
        await Assert.That(tenant.Current).IsNull();
    }

    /// <summary>
    /// 验证验签调用方携带的租户优先于解析器来源
    /// </summary>
    [Test]
    public async Task Middleware_VerifiedCallerTenant_WinsOverResolver()
    {
        var context = CreateContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        context.Request.Headers["X-Furion-Tenant"] = "globex";
        context.Features.Set<IFurionPluginCallerFeature>(new FurionPluginCallerFeature("caller", "acme"));
        var tenant = new FurionTenant();
        string? observed = null;

        await CreateMiddleware(tenant, _ =>
        {
            observed = tenant.TenantId;
            return Task.CompletedTask;
        }).InvokeAsync(context);

        await Assert.That(observed).IsEqualTo("acme");
        await Assert.That(context.GetFurionTenant()!.TenantId).IsEqualTo("acme");
    }

    /// <summary>
    /// 验证验签调用方携带非法租户时按 400 拒绝且绝不续行
    /// </summary>
    [Test]
    public async Task Middleware_VerifiedCallerWithIllegalTenant_RejectsWith400()
    {
        var context = CreateContext();
        context.Features.Set<IFurionPluginCallerFeature>(new FurionPluginCallerFeature("caller", "acme/corp"));
        var nextCalled = false;

        await CreateMiddleware(new FurionTenant(), _ => { nextCalled = true; return Task.CompletedTask; }).InvokeAsync(context);

        await Assert.That(nextCalled).IsFalse();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
        await Assert.That(context.GetFurionTenant()).IsNull();
        await Assert.That(await ReadBodyAsync(context)).Contains("tenant.invalid");
    }

    /// <summary>
    /// 验证非法来源按 400 拒绝且绝不续行
    /// </summary>
    [Test]
    public async Task Middleware_IllegalTenant_RejectsWith400()
    {
        var context = CreateContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        context.Request.Headers["X-Furion-Tenant"] = "acme/corp";
        var nextCalled = false;

        await CreateMiddleware(new FurionTenant(), _ => { nextCalled = true; return Task.CompletedTask; }).InvokeAsync(context);

        await Assert.That(nextCalled).IsFalse();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
        await Assert.That(context.GetFurionTenant()).IsNull();
        await Assert.That(await ReadBodyAsync(context)).Contains("tenant.invalid");
    }

    /// <summary>
    /// 验证中间件空上下文抛参数异常
    /// </summary>
    [Test]
    public async Task Middleware_NullContext_Throws()
    {
        var exception = (await Assert.That(() => CreateMiddleware(new FurionTenant(), _ => Task.CompletedTask).InvokeAsync(null!)).ThrowsExactly<ArgumentNullException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("context");
    }

    /// <summary>
    /// 验证真实宿主按请求头定域且不跨请求泄漏
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Host_ResolvesPerRequestWithoutLeak(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IFurionPluginRegistry>(new TestHelpers.FakeRouteRegistry());
        builder.Services.AddSingleton<IFurionPluginHost>(new TestHelpers.FakePluginHost());
        builder.AddFurion();
        builder.Services.Configure<FurionTenantOptions>(static options =>
        {
            options.HeaderName = FurionDefaults.TenantHeaderName;
            options.AllowUnauthenticatedHeader = true;
        });
        var app = builder.Build();
        app.UseFurion();
        app.MapGet("/tenant-probe", static (HttpContext context, IFurionTenant tenant) =>
            $"{context.GetFurionTenant()?.TenantId}|{tenant.TenantId}|{tenant.QualifyKey("cache.key")}");

        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        try
        {
            using var client = new HttpClient();
            using var request = new HttpRequestMessage(HttpMethod.Get, app.Urls.First() + "/tenant-probe");
            request.Headers.Add("X-Furion-Tenant", "acme");
            var first = await client.SendAsync(request, cancellationToken);
            await Assert.That(await first.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("acme|acme|acme@cache.key");

            var second = await client.GetAsync(app.Urls.First() + "/tenant-probe", cancellationToken);
            await Assert.That(await second.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("||cache.key");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证自定义租户实现启动时快速失败并指向解析器扩展点
    /// </summary>
    [Test]
    public async Task Host_CustomTenantImplementation_FailsFastWithResolverGuidance()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton<IFurionPluginRegistry>(new TestHelpers.FakeRouteRegistry());
        builder.Services.AddSingleton<IFurionPluginHost>(new TestHelpers.FakePluginHost());
        builder.Services.AddSingleton<IFurionTenant>(new UnsupportedTenant());
        builder.AddFurion();
        using var app = builder.Build();

        var exception = (await Assert.That(() => app.UseFurion()).ThrowsExactly<FurionModuleException>())!;

        var inner = (await Assert.That(exception.InnerException).IsTypeOf<InvalidOperationException>())!;
        await Assert.That(inner.Message).Contains("IFurionTenantResolver");
    }

    /// <summary>
    /// 验证真实宿主按 400 拒绝非法租户标识
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Host_IllegalTenant_RejectsWith400(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSingleton<IFurionPluginRegistry>(new TestHelpers.FakeRouteRegistry());
        builder.Services.AddSingleton<IFurionPluginHost>(new TestHelpers.FakePluginHost());
        builder.AddFurion();
        builder.Services.Configure<FurionTenantOptions>(static options =>
        {
            options.HeaderName = FurionDefaults.TenantHeaderName;
            options.AllowUnauthenticatedHeader = true;
        });
        var app = builder.Build();
        app.UseFurion();
        app.MapGet("/tenant-probe", static (HttpContext context) => context.GetFurionTenant()?.TenantId ?? "none");

        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        try
        {
            using var client = new HttpClient();
            using var request = new HttpRequestMessage(HttpMethod.Get, app.Urls.First() + "/tenant-probe");
            request.Headers.Add("X-Furion-Tenant", "acme/corp");
            var response = await client.SendAsync(request, cancellationToken);

            await Assert.That((int)response.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
            await Assert.That(await response.Content.ReadAsStringAsync(cancellationToken)).Contains("tenant.invalid");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 按选项用默认解析器解析租户
    /// </summary>
    /// <param name="options">解析选项</param>
    /// <param name="context">HTTP 上下文，默认空</param>
    /// <returns>解析结果</returns>
    private static ValueTask<FurionTenantIdentity?> ResolveAsync(FurionTenantOptions options, HttpContext? context = null)
    {
        var target = context ?? CreateContext();
        return new FurionDefaultTenantResolver(Options.Create(options)).ResolveAsync(new FurionTenantResolveContext(target, target.RequestServices));
    }

    /// <summary>
    /// 创建携带默认来源的中间件
    /// </summary>
    /// <param name="tenant">租户上下文</param>
    /// <param name="next">后续请求委托</param>
    /// <returns>租户中间件</returns>
    private static FurionTenantMiddleware CreateMiddleware(IFurionTenant tenant, RequestDelegate next) => new(next, tenant, NullLogger<FurionTenantMiddleware>.Instance);

    /// <summary>
    /// 创建请求上下文
    /// </summary>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext CreateContext() => new() { RequestServices = new ServiceCollection().AddLogging().AddSingleton<IFurionTenantResolver>(new FurionDefaultTenantResolver(Options.Create(new FurionTenantOptions { HeaderName = FurionDefaults.TenantHeaderName }))).BuildServiceProvider(), Response = { Body = new MemoryStream() } };

    /// <summary>
    /// 读取响应体文本
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应体文本</returns>
    private static async Task<string> ReadBodyAsync(HttpContext context, CancellationToken cancellationToken = default)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, leaveOpen: true);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    /// <summary>
    /// 不支持请求作用域切换的自定义租户实现
    /// </summary>
    private sealed class UnsupportedTenant : IFurionTenant
    {
        /// <inheritdoc />
        public FurionTenantIdentity? Current => null;

        /// <inheritdoc />
        public string? TenantId => null;

        /// <inheritdoc />
        public string? KeyPrefix => null;

        /// <inheritdoc />
        public string QualifyKey(string key) => key;

        /// <inheritdoc />
        public string QualifyPath(string path) => path;
    }
}
