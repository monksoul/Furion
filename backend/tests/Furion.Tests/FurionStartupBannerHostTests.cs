// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.PlatformModules;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;
using System.Security.Claims;

namespace Furion.Tests;

/// <summary>
/// 启动横幅内容测试
/// </summary>
/// <remarks>
/// 横幅必须包含监听地址与管理台地址，不能只有版本号与插件数量。
/// </remarks>
public sealed class FurionStartupBannerHostTests
{
    /// <summary>
    /// 验证横幅同时打印监听地址与管理台地址
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_PrintsListenAndConsoleAddresses(CancellationToken cancellationToken)
    {
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(new FurionPluginRecord
        {
            PluginId = "admin-console",
            Manifest = new FurionPluginManifest
            {
                Id = "admin-console",
                Name = "admin-console",
                Version = "1.0.0",
                Entry = "admin-console.dll",
                MountAt = FurionPluginMountSlot.Admin
            },
            State = FurionPluginState.Enabled,
            InstallPath = "admin-console",
            InstalledAtUtc = DateTimeOffset.UnixEpoch
        });
        registry.AdminMount = registry.Records[0];
        var logger = new RecordingLogger();
        var lifetime = new FakeLifetime();
        var host = new FurionStartupBannerHost(registry, logger, new TestHostEnvironment(), new FurionOptions(), new FurionStartupBannerState(), new FurionProductionSafetyFacts(), lifetime,
            new FakeServer("http://127.0.0.1:5120"));

        await host.StartAsync(cancellationToken);
        await Assert.That(logger.Message).IsNull();
        lifetime.Start();

        await Assert.That(logger.Message).IsNotNull();
        await Assert.That(logger.Message!).Contains("listen       http://127.0.0.1:5120");
        await Assert.That(logger.Message!).Contains("root         not mounted");
        await Assert.That(logger.Message!).Contains("console      http://127.0.0.1:5120/furion/");
    }

    /// <summary>
    /// 验证横幅打印认证与密钥口径
    /// </summary>
    /// <remarks>
    /// 运维要一眼看出当前是否挂了认证插件、密钥环是不是临时密钥。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_PrintsAuthAndKeysLines(CancellationToken cancellationToken)
    {
        var facts = new FurionProductionSafetyFacts();
        facts.MarkExternalLoginKeysEphemeral();
        var logger = new RecordingLogger();
        var lifetime = new FakeLifetime();
        var host = new FurionStartupBannerHost(new TestHelpers.FakeRouteRegistry(), logger, new TestHostEnvironment(), new FurionOptions(), new FurionStartupBannerState(), facts, lifetime,
            new FakeServer("http://127.0.0.1:5120"));

        await host.StartAsync(cancellationToken);
        lifetime.Start();

        await Assert.That(logger.Message!).Contains("auth         none (no authentication provider registered)");
        await Assert.That(logger.Message!).Contains("keys         in-process (temporary, lost on restart)");
    }

    /// <summary>
    /// 验证插件作用域注册的守门契约使横幅报告插件守门
    /// </summary>
    /// <remarks>
    /// 守门契约注册在插件作用域，根容器解析不到。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_WithPluginAuthenticationGate_PrintsPluginGate(CancellationToken cancellationToken)
    {
        var root = new ServiceCollection().BuildServiceProvider();
        var dynamicServices = new FurionDynamicServiceRegistry(root);
        dynamicServices.Register("furion-identity", ServiceDescriptor.Scoped(typeof(IFurionAuthenticationGate), typeof(BannerTestGate)));
        using var services = new ServiceCollection().AddSingleton(dynamicServices).BuildServiceProvider();
        var logger = new RecordingLogger();
        var lifetime = new FakeLifetime();
        var host = new FurionStartupBannerHost(new TestHelpers.FakeRouteRegistry(), logger, new TestHostEnvironment(), new FurionOptions(), new FurionStartupBannerState(), new FurionProductionSafetyFacts(), lifetime,
            new FakeServer("http://127.0.0.1:5120"), services: services);

        await host.StartAsync(cancellationToken);
        lifetime.Start();

        await Assert.That(logger.Message!).Contains("auth         plugin gate (FurionBearer)");
    }

    /// <summary>
    /// 横幅认证口径测试用的认证守门替身
    /// </summary>
    private sealed class BannerTestGate : IFurionAuthenticationGate
    {
        /// <inheritdoc />
        public Task<ClaimsPrincipal?> ValidateTokenAsync(string token, CancellationToken cancellationToken = default) =>
            Task.FromResult<ClaimsPrincipal?>(null);

        /// <inheritdoc />
        public Task<bool> CheckPermissionAsync(ClaimsPrincipal principal, string permission, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }

    /// <summary>
    /// 验证没有控制台插件时明确写出未挂载
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_WithoutConsoleMount_ReportsNotMounted(CancellationToken cancellationToken)
    {
        var registry = new TestHelpers.FakeRouteRegistry();
        var logger = new RecordingLogger();
        var lifetime = new FakeLifetime();
        var host = new FurionStartupBannerHost(registry, logger, new TestHostEnvironment(), new FurionOptions(), new FurionStartupBannerState(), new FurionProductionSafetyFacts(), lifetime, new FakeServer(null));

        await host.StartAsync(cancellationToken);
        lifetime.Start();

        await Assert.That(logger.Message).IsNotNull();
        await Assert.That(logger.Message!).Contains("listen       \n");
        await Assert.That(logger.Message!).Contains("root         not mounted");
        await Assert.That(logger.Message!).Contains("console      not mounted");
    }

    /// <summary>
    /// 验证根前端插件占用站点根地址
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_RootMount_PrintsRootAddress(CancellationToken cancellationToken)
    {
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(new FurionPluginRecord
        {
            PluginId = "site",
            Manifest = new FurionPluginManifest
            {
                Id = "site",
                Name = "site",
                Version = "1.0.0",
                Entry = "site.dll",
                MountAt = FurionPluginMountSlot.Root
            },
            State = FurionPluginState.Enabled,
            InstallPath = "site",
            InstalledAtUtc = DateTimeOffset.UnixEpoch
        });
        registry.RootMount = registry.Records[0];
        var logger = new RecordingLogger();
        var lifetime = new FakeLifetime();
        var host = new FurionStartupBannerHost(registry, logger, new TestHostEnvironment(), new FurionOptions(), new FurionStartupBannerState(), new FurionProductionSafetyFacts(), lifetime, new FakeServer("http://127.0.0.1:5120"));

        await host.StartAsync(cancellationToken);
        lifetime.Start();

        await Assert.That(logger.Message).IsNotNull();
        await Assert.That(logger.Message!).Contains("root         http://127.0.0.1:5120/");
        await Assert.That(logger.Message!).Contains("console      not mounted");
    }

    /// <summary>
    /// 验证控制台插件拿不到监听地址时横幅不写地址
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_ConsoleMountedWithoutAddress_ReportsUnknown(CancellationToken cancellationToken)
    {
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(new FurionPluginRecord
        {
            PluginId = "admin-console",
            Manifest = new FurionPluginManifest
            {
                Id = "admin-console",
                Name = "admin-console",
                Version = "1.0.0",
                Entry = "admin-console.dll",
                MountAt = FurionPluginMountSlot.Admin
            },
            State = FurionPluginState.Enabled,
            InstallPath = "admin-console",
            InstalledAtUtc = DateTimeOffset.UnixEpoch
        });
        registry.AdminMount = registry.Records[0];
        var logger = new RecordingLogger();
        var lifetime = new FakeLifetime();
        var host = new FurionStartupBannerHost(registry, logger, new TestHostEnvironment(), new FurionOptions(), new FurionStartupBannerState(), new FurionProductionSafetyFacts(), lifetime, new FakeServer(null));

        await host.StartAsync(cancellationToken);
        lifetime.Start();

        await Assert.That(logger.Message).IsNotNull();
        await Assert.That(logger.Message!).Contains("listen       \n");
        await Assert.That(logger.Message!).Contains("root         not mounted");
        await Assert.That(logger.Message!).Contains("console      \n");
    }

    /// <summary>
    /// 插件提供的启动通知随启动横幅输出并带插件归属
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_PluginStartupNotices_AreRenderedWithAttribution(CancellationToken cancellationToken)
    {
        var registry = new TestHelpers.FakeRouteRegistry();
        var logger = new RecordingLogger();
        var notices = new FurionStartupNoticeCollector();
        notices.Collect("furion-identity", ["initial administrator: furion / secret-password", "credentials file: /tmp/initial-admin.json"]);
        var lifetime = new FakeLifetime();
        var host = new FurionStartupBannerHost(registry, logger, new TestHostEnvironment(), new FurionOptions(), new FurionStartupBannerState(), new FurionProductionSafetyFacts(), lifetime, new FakeServer("http://127.0.0.1:5120"), notices);

        await host.StartAsync(cancellationToken);
        lifetime.Start();

        await Assert.That(logger.Message).IsNotNull();
        await Assert.That(logger.Message!).Contains("notice       [furion-identity] initial administrator: furion / secret-password");
        await Assert.That(logger.Message!).Contains("notice       [furion-identity] credentials file: /tmp/initial-admin.json");
    }

    /// <summary>
    /// 验证通知收集器按单插件与全局上限截断并去除首尾空白
    /// </summary>
    [Test]
    public async Task Collector_AppliesPerPluginAndGlobalCaps()
    {
        var collector = new FurionStartupNoticeCollector();
        collector.Collect("first", ["  one  ", "two", "three", "four", "five"]);
        for (var index = 0; index < 6; index++)
        {
            collector.Collect("plugin-" + index, ["a", "b", "c", "d"]);
        }

        var snapshot = collector.Snapshot();
        await Assert.That(snapshot.Count(static notice => notice.PluginId == "first")).IsEqualTo(4);
        await Assert.That(snapshot[0].Text).IsEqualTo("one");
        await Assert.That(snapshot).Count().IsEqualTo(16);
    }

    /// <summary>
    /// 固定地址的服务器替身
    /// </summary>
    /// <param name="address">监听地址，为空表示没有地址特性</param>
    private sealed class FakeServer(string? address) : IServer
    {
        /// <inheritdoc />
        public IFeatureCollection Features { get; } = CreateFeatures(address);

        /// <inheritdoc />
        public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken) where TContext : notnull => Task.CompletedTask;

        /// <inheritdoc />
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public void Dispose()
        {
        }

        /// <summary>
        /// 构造地址特性集合
        /// </summary>
        /// <param name="value">监听地址</param>
        /// <returns>特性集合</returns>
        private static IFeatureCollection CreateFeatures(string? value)
        {
            var features = new FeatureCollection();
            if (value is not null)
            {
                var addresses = new ServerAddressesFeature();
                addresses.Addresses.Add(value);
                features.Set<IServerAddressesFeature>(addresses);
            }

            return features;
        }
    }

    /// <summary>
    /// 验证横幅逐条列出失败插件与错误码
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PrintBanner_ListsFailedPluginsWithErrorCodes(CancellationToken cancellationToken)
    {
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(new FurionPluginRecord
        {
            PluginId = "broken-plugin",
            Manifest = new FurionPluginManifest
            {
                Id = "broken-plugin",
                Name = "broken-plugin",
                Version = "9.9.9",
                Entry = "broken-plugin.dll"
            },
            State = FurionPluginState.Failed,
            Failure = "plugin.activation_failed: constructor threw",
            InstallPath = "broken-plugin",
            InstalledAtUtc = DateTimeOffset.UnixEpoch
        });
        var logger = new RecordingLogger();
        var lifetime = new FakeLifetime();
        var host = new FurionStartupBannerHost(registry, logger, new TestHostEnvironment(), new FurionOptions(), new FurionStartupBannerState(), new FurionProductionSafetyFacts(), lifetime, new FakeServer("http://127.0.0.1:5120"));

        await host.StartAsync(cancellationToken);
        lifetime.Start();

        var failure = logger.Entries.FirstOrDefault(entry => entry.Level == LogLevel.Error).Message;
        await Assert.That(failure).IsNotNull().Because("failed plugins must be listed with their error code and remedy");
        await Assert.That(failure!).Contains("broken-plugin");
        await Assert.That(failure!).Contains("plugin.activation_failed");
        await Assert.That(failure!).Contains("remedy");
    }

    /// <summary>
    /// 可手动触发的宿主生命周期替身
    /// </summary>
    private sealed class FakeLifetime : IHostApplicationLifetime
    {
        /// <summary>
        /// 应用启动事件的取消源
        /// </summary>
        private readonly CancellationTokenSource _started = new();

        /// <inheritdoc />
        public CancellationToken ApplicationStarted => _started.Token;

        /// <inheritdoc />
        public CancellationToken ApplicationStopping => CancellationToken.None;

        /// <inheritdoc />
        public CancellationToken ApplicationStopped => CancellationToken.None;

        /// <summary>
        /// 触发应用启动事件
        /// </summary>
        public void Start() => _started.Cancel();

        /// <inheritdoc />
        public void StopApplication()
        {
        }
    }

    /// <summary>
    /// 记录全部日志的日志器
    /// </summary>
    private sealed class RecordingLogger : ILogger<FurionStartupBannerHost>
    {
        /// <summary>
        /// 首条信息级日志文本
        /// </summary>
        public string? Message { get; private set; }

        /// <summary>
        /// 已记录的全部日志与级别
        /// </summary>
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            var text = formatter(state, exception);
            Entries.Add((logLevel, text));
            if (logLevel == LogLevel.Information && Message is null)
            {
                Message = text;
            }
        }
    }

    /// <summary>
    /// 固定环境名的宿主环境替身
    /// </summary>
    private sealed class TestHostEnvironment : IHostEnvironment
    {
        /// <inheritdoc />
        public string EnvironmentName { get; set; } = "Production";

        /// <inheritdoc />
        public string ApplicationName { get; set; } = "Furion.Tests";

        /// <inheritdoc />
        public string ContentRootPath { get; set; } = Path.GetTempPath();

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
