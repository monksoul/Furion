// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using System.Security.Claims;

namespace Furion.Tests;

/// <summary>
/// 匿名请求携带租户头告警的测试
/// </summary>
/// <remarks>
/// 请求头来源默认关闭，开启后未认证请求携带租户头时递增告警计数并忽略这个请求头，只有显式允许才采纳。
/// 已认证请求携带租户头不误报。
/// </remarks>
public sealed class FurionTenantHeaderWarningTests
{
    /// <summary>
    /// 验证匿名请求携带租户头触发告警计数
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AnonymousRequest_WithTenantHeader_Warns(CancellationToken cancellationToken)
    {
        var resolver = new FurionDefaultTenantResolver(Options.Create(new FurionTenantOptions { HeaderName = FurionDefaults.TenantHeaderName }));
        var context = CreateContext();
        context.Request.Headers["X-Furion-Tenant"] = "acme";

        var resolution = await resolver.ResolveAsync(new FurionTenantResolveContext(context, context.RequestServices), cancellationToken);

        await Assert.That(resolution).IsNull();
        await Assert.That(resolver.AnonymousHeaderWarnings).IsEqualTo(1);
    }

    /// <summary>
    /// 验证多次匿名携带租户头告警计数累加
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AnonymousRequest_RepeatedWarnings_Accumulate(CancellationToken cancellationToken)
    {
        var resolver = new FurionDefaultTenantResolver(Options.Create(new FurionTenantOptions { HeaderName = FurionDefaults.TenantHeaderName }));

        for (var index = 0; index < 3; index++)
        {
            var context = CreateContext();
            context.Request.Headers["X-Furion-Tenant"] = "acme";
            await resolver.ResolveAsync(new FurionTenantResolveContext(context, context.RequestServices), cancellationToken);
        }

        await Assert.That(resolver.AnonymousHeaderWarnings).IsEqualTo(3);
    }

    /// <summary>
    /// 验证已认证请求携带租户头不触发告警
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AuthenticatedRequest_WithTenantHeader_DoesNotWarn(CancellationToken cancellationToken)
    {
        var resolver = new FurionDefaultTenantResolver(Options.Create(new FurionTenantOptions { HeaderName = FurionDefaults.TenantHeaderName }));
        var context = CreateContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity("Test"));
        context.Request.Headers["X-Furion-Tenant"] = "acme";

        var resolution = await resolver.ResolveAsync(new FurionTenantResolveContext(context, context.RequestServices), cancellationToken);

        await Assert.That(resolution!.TenantId).IsEqualTo("acme");
        await Assert.That(resolver.AnonymousHeaderWarnings).IsEqualTo(0);
    }

    /// <summary>
    /// 验证显式允许时匿名请求的租户头生效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AnonymousRequest_WithExplicitPermission_UsesHeader(CancellationToken cancellationToken)
    {
        var resolver = new FurionDefaultTenantResolver(Options.Create(new FurionTenantOptions { HeaderName = FurionDefaults.TenantHeaderName, AllowUnauthenticatedHeader = true }));
        var context = CreateContext();
        context.Request.Headers["X-Furion-Tenant"] = "acme";

        var resolution = await resolver.ResolveAsync(new FurionTenantResolveContext(context, context.RequestServices), cancellationToken);

        await Assert.That(resolution!.TenantId).IsEqualTo("acme");
        await Assert.That(resolver.AnonymousHeaderWarnings).IsEqualTo(0);
    }

    /// <summary>
    /// 验证请求头来源默认关闭时既不解析也不告警
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AnonymousRequest_HeaderSourceOff_DoesNotWarnOrResolve(CancellationToken cancellationToken)
    {
        var resolver = new FurionDefaultTenantResolver(Options.Create(new FurionTenantOptions()));
        var context = CreateContext();
        context.Request.Headers["X-Furion-Tenant"] = "acme";

        var resolution = await resolver.ResolveAsync(new FurionTenantResolveContext(context, context.RequestServices), cancellationToken);

        await Assert.That(resolution).IsNull();
        await Assert.That(resolver.AnonymousHeaderWarnings).IsEqualTo(0);
    }

    /// <summary>
    /// 验证十次匿名携带租户头在三十秒窗口内只输出一条告警
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TenRequestsOneWarning(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var logger = new RecordingLogger<FurionDefaultTenantResolver>();
        var resolver = new FurionDefaultTenantResolver(
            Options.Create(new FurionTenantOptions { HeaderName = FurionDefaults.TenantHeaderName }),
            logger,
            clock);

        for (var index = 0; index < 10; index++)
        {
            var context = CreateContext();
            context.Request.Headers["X-Furion-Tenant"] = "acme";
            await resolver.ResolveAsync(new FurionTenantResolveContext(context, context.RequestServices), cancellationToken);
        }

        await Assert.That(resolver.AnonymousHeaderWarnings).IsEqualTo(10);
        await Assert.That(logger.WarningCount).IsEqualTo(1);

        clock.Advance(TimeSpan.FromSeconds(30));
        var next = CreateContext();
        next.Request.Headers["X-Furion-Tenant"] = "acme";
        await resolver.ResolveAsync(new FurionTenantResolveContext(next, next.RequestServices), cancellationToken);

        await Assert.That(logger.WarningCount).IsEqualTo(2);
    }

    /// <summary>
    /// 记录告警条数的日志记录器
    /// </summary>
    /// <typeparam name="TCategoryName">日志类别</typeparam>
    private sealed class RecordingLogger<TCategoryName> : ILogger<TCategoryName>
    {
        /// <summary>
        /// 告警条数
        /// </summary>
        public int WarningCount { get; private set; }

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                WarningCount++;
            }
        }
    }

    /// <summary>
    /// 创建请求上下文
    /// </summary>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        context.RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider();
        return context;
    }
}
