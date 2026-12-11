// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Primitives;

namespace Furion.Tests;

/// <summary>
/// 插件端点默认授权极性的测试
/// </summary>
/// <remarks>
/// 未标注授权的插件端点与 hub 在宿主启动时报告。
/// 打开 RequirePluginAuthorization 后未标注授权的端点补登录要求。
/// </remarks>
public sealed class FurionPluginAuthorizationDefaultsTests
{
    /// <summary>
    /// 验证启动审计报告未标注授权的插件端点与 hub
    /// </summary>
    [Test]
    public async Task UntaggedPluginEndpointAndHub_AreReportedAtStartup()
    {
        var logger = new CapturingLogger();
        var options = new FurionOptions();
        var source = new StaticEndpointDataSource(
        [
            Endpoint("/furion/acme/list", "GET /furion/acme/list", new FurionPluginEndpointMetadata("acme")),
            Endpoint("/furion/acme/secure", "GET /furion/acme/secure", new FurionPluginEndpointMetadata("acme"), new AuthorizeAttribute { Policy = FurionDefaults.FurionPolicyName }),
            Endpoint("/furion/acme/hub", "hub /furion/acme/hub", new FurionPluginEndpointMetadata("acme"), new HubMetadata(typeof(FakeHub)))
        ]);
        var lifetime = new TestApplicationLifetime();
        var host = new FurionPluginAuthorizationAuditHost([source], options, lifetime, logger);

        await host.StartAsync(CancellationToken.None);
        await Assert.That(logger.Warnings).IsEmpty()
            .Because("the audit must wait until the application started so that endpoint sources are populated.");
        lifetime.NotifyStarted();

        await Assert.That(logger.Warnings.Any(message => message.Contains("/furion/acme/list", StringComparison.Ordinal))).IsTrue()
            .Because("an untagged plugin endpoint must be reported at startup.");
        await Assert.That(logger.Warnings.Any(message => message.Contains(nameof(FakeHub), StringComparison.Ordinal))).IsTrue()
            .Because("an untagged plugin hub must be reported at startup.");
        await Assert.That(logger.Warnings.Any(message => message.Contains("/furion/acme/secure", StringComparison.Ordinal))).IsFalse()
            .Because("an explicitly authorized endpoint must not be reported.");
    }

    /// <summary>
    /// 验证打开开关后未标注授权的端点补登录要求
    /// </summary>
    [Test]
    public async Task RequirePluginAuthorization_AddsFurionPolicyToUntaggedEndpoint()
    {
        var untagged = new List<object> { new FurionPluginEndpointMetadata("acme") };
        _ = FurionPluginEndpointAuthorization.Normalize(untagged, "acme", requireAuthorization: true);
        await Assert.That(untagged.OfType<AuthorizeAttribute>().Any(auth => auth.Policy == FurionDefaults.FurionPolicyName)).IsTrue();

        var defaulted = new List<object> { new FurionPluginEndpointMetadata("acme") };
        _ = FurionPluginEndpointAuthorization.Normalize(defaulted, "acme", requireAuthorization: false);
        await Assert.That(defaulted.OfType<AuthorizeAttribute>()).IsEmpty();

        var anonymous = new List<object> { new FurionPluginEndpointMetadata("acme"), new AllowAnonymousAttribute() };
        _ = FurionPluginEndpointAuthorization.Normalize(anonymous, "acme", requireAuthorization: true);
        await Assert.That(anonymous.OfType<AuthorizeAttribute>()).IsEmpty()
            .Because("explicit anonymous endpoints must stay anonymous.");
    }

    /// <summary>
    /// 生成一个插件路由端点
    /// </summary>
    /// <param name="pattern">路由模板</param>
    /// <param name="displayName">显示名</param>
    /// <param name="metadata">端点元数据</param>
    /// <returns>路由端点</returns>
    private static RouteEndpoint Endpoint(string pattern, string displayName, params object[] metadata) =>
        new(static _ => Task.CompletedTask, RoutePatternFactory.Parse(pattern), order: 0, new EndpointMetadataCollection(metadata), displayName);

    /// <summary>
    /// 固定列表的端点数据源
    /// </summary>
    /// <param name="endpoints">端点清单</param>
    private sealed class StaticEndpointDataSource(Endpoint[] endpoints) : EndpointDataSource
    {
        /// <inheritdoc />
        public override IReadOnlyList<Endpoint> Endpoints => endpoints;

        /// <inheritdoc />
        public override IChangeToken GetChangeToken() => new CancellationChangeToken(CancellationToken.None);
    }

    /// <summary>
    /// 记录警告日志的日志器
    /// </summary>
    private sealed class CapturingLogger : ILogger<FurionPluginAuthorizationAuditHost>
    {
        /// <summary>
        /// 警告消息
        /// </summary>
        public List<string> Warnings { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }

    /// <summary>
    /// 测试用 hub
    /// </summary>
    private sealed class FakeHub : Hub;

    /// <summary>
    /// 可在测试中主动触发 ApplicationStarted 的宿主生命周期
    /// </summary>
    private sealed class TestApplicationLifetime : IHostApplicationLifetime
    {
        /// <summary>
        /// 启动完成令牌
        /// </summary>
        private readonly CancellationTokenSource _started = new();

        /// <summary>
        /// 停止中令牌
        /// </summary>
        private readonly CancellationTokenSource _stopping = new();

        /// <summary>
        /// 已停止令牌
        /// </summary>
        private readonly CancellationTokenSource _stopped = new();

        /// <inheritdoc />
        public CancellationToken ApplicationStarted => _started.Token;

        /// <inheritdoc />
        public CancellationToken ApplicationStopping => _stopping.Token;

        /// <inheritdoc />
        public CancellationToken ApplicationStopped => _stopped.Token;

        /// <inheritdoc />
        public void StopApplication()
        {
            _stopping.Cancel();
            _stopped.Cancel();
        }

        /// <summary>
        /// 触发应用启动完成回调
        /// </summary>
        public void NotifyStarted() => _started.Cancel();
    }
}
