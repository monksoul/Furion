// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Scope.Events;
using Microsoft.Extensions.Options;

namespace Furion.Tests;

/// <summary>
/// 插件登记宿主管线服务选项时的运行期告警测试
/// </summary>
/// <remarks>
/// 宿主管线服务选项只在宿主根容器生效，插件里登记不会生效。
/// 插件自身程序集发起登记时，激活期同时发出告警事件与警告日志。
/// </remarks>
public sealed class FurionHostSurfaceAwarenessTests
{
    /// <summary>
    /// 插件登记宿主管线服务选项时发出告警事件与警告日志
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_PluginRegisteringHostOption_EmitsWarningEventAndLog(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        var logs = new List<string>();
        try
        {
            var snippets = Path.Combine(directory, "snippets");
            Directory.CreateDirectory(snippets);
            File.WriteAllText(Path.Combine(snippets, "Plugin.cs"), """
                using System.Threading;
                using System.Threading.Tasks;
                using Furion;
                using Furion.Modules;
                using Microsoft.AspNetCore.Mvc;
                using Microsoft.Extensions.DependencyInjection;

                public sealed class HostSurfaceWarningPlugin : IFurionPlugin
                {
                    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

                    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
                }

                public sealed class HostSurfaceWarningModule : IFurionModule
                {
                    public void ConfigureBuilder(FurionModuleBuilderContext context)
                    {
                        context.Services.Configure<MvcOptions>(static options => options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true);
                    }

                    public void ConfigureApp(FurionModuleAppContext context)
                    {
                    }
                }
                """);
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            var entry = FurionTestPluginCompiler.Compile(directory, "host-surface-warning", ["snippets/**"]);

            using var graph = await HostGraph.Build(configure: services => services.AddLogging(builder => builder.AddProvider(new CapturingLoggerProvider(logs))));
            FurionPluginHostSurfaceIgnoredEvent? observed = null;
            using var subscription = graph.Bus.Subscribe<FurionPluginHostSurfaceIgnoredEvent>((payload, _) =>
            {
                observed = payload;
                return Task.CompletedTask;
            });
            var record = CreateRecord(directory, entry, "host-surface-warning");

            await graph.Host.ActivateAsync(record, cancellationToken);
            try
            {
                await Assert.That(observed).IsNotNull();
                await Assert.That(observed!.PluginId).IsEqualTo("host-surface-warning");
                await Assert.That(observed.TotalCount).IsEqualTo(1);
                await Assert.That(observed.UnlistedCount).IsEqualTo(0);
                await Assert.That(observed.ServiceTypeNames).HasSingleItem();
                await Assert.That(observed.ServiceTypeNames[0]).IsEqualTo("IConfigureOptions<MvcOptions>");

                var warning = logs.FirstOrDefault(static line => line.Contains(FurionDefaults.PluginHostSurfaceRegistrationIgnoredCode, StringComparison.Ordinal));
                await Assert.That(warning).IsNotNull();
                await Assert.That(warning).StartsWith("Plugin 'host-surface-warning'");
                await Assert.That(warning).Contains("registered 1 host pipeline service that cannot take effect");
                await Assert.That(warning).Contains("\n        IConfigureOptions<MvcOptions>");
                await Assert.That(warning).EndsWith("      ErrorCode=plugin.host_surface_registration_ignored.");
            }
            finally
            {
                await graph.Host.DeactivateAsync(record, cancellationToken: cancellationToken);
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 插件登记多个宿主管线服务选项时告警使用复数名词
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_PluginRegisteringMultipleHostOptions_EmitsPluralWarning(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        var logs = new List<string>();
        try
        {
            var snippets = Path.Combine(directory, "snippets");
            Directory.CreateDirectory(snippets);
            File.WriteAllText(Path.Combine(snippets, "Plugin.cs"), """
                using System.Threading;
                using System.Threading.Tasks;
                using Furion;
                using Furion.Modules;
                using Microsoft.AspNetCore.Routing;
                using Microsoft.Extensions.DependencyInjection;

                public sealed class HostSurfacePluralPlugin : IFurionPlugin
                {
                    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

                    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
                }

                public sealed class HostSurfacePluralModule : IFurionModule
                {
                    public void ConfigureBuilder(FurionModuleBuilderContext context)
                    {
                        context.Services.Configure<RouteOptions>(static options => options.LowercaseUrls = true);
                        context.Services.Configure<RouteHandlerOptions>(static options => options.ThrowOnBadRequest = true);
                    }

                    public void ConfigureApp(FurionModuleAppContext context)
                    {
                    }
                }
                """);
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            var entry = FurionTestPluginCompiler.Compile(directory, "host-surface-plural", ["snippets/**"]);

            using var graph = await HostGraph.Build(configure: services => services.AddLogging(builder => builder.AddProvider(new CapturingLoggerProvider(logs))));
            FurionPluginHostSurfaceIgnoredEvent? observed = null;
            using var subscription = graph.Bus.Subscribe<FurionPluginHostSurfaceIgnoredEvent>((payload, _) =>
            {
                observed = payload;
                return Task.CompletedTask;
            });
            var record = CreateRecord(directory, entry, "host-surface-plural");

            await graph.Host.ActivateAsync(record, cancellationToken);
            try
            {
                await Assert.That(observed).IsNotNull();
                await Assert.That(observed!.TotalCount).IsEqualTo(2);
                await Assert.That(observed.UnlistedCount).IsEqualTo(0);
                await Assert.That(observed.ServiceTypeNames).Count().IsEqualTo(2);
                await Assert.That(observed.ServiceTypeNames).Contains(static name => name == "IConfigureOptions<RouteOptions>");
                await Assert.That(observed.ServiceTypeNames).Contains(static name => name == "IConfigureOptions<RouteHandlerOptions>");

                var warning = logs.FirstOrDefault(static line => line.Contains(FurionDefaults.PluginHostSurfaceRegistrationIgnoredCode, StringComparison.Ordinal));
                await Assert.That(warning).IsNotNull();
                await Assert.That(warning).Contains("registered 2 host pipeline services that cannot take effect");
                await Assert.That(warning).EndsWith("      ErrorCode=plugin.host_surface_registration_ignored.");
            }
            finally
            {
                await graph.Host.DeactivateAsync(record, cancellationToken: cancellationToken);
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 框架自带的宿主面选项配置不产生告警
    /// </summary>
    [Test]
    public async Task CollectIgnoredRegistrations_FrameworkOptionSetups_AreNotReported()
    {
        var signalRServices = new ServiceCollection();
        signalRServices.AddSignalR();
        await Assert.That(FurionHostSurfaceBoundary.CollectIgnoredRegistrations(signalRServices, 0, 16)).IsEmpty();

        var mvcServices = new ServiceCollection();
        mvcServices.AddMvcCore();
        await Assert.That(FurionHostSurfaceBoundary.CollectIgnoredRegistrations(mvcServices, 0, 16)).DoesNotContain("IConfigureOptions<MvcOptions>");
    }

    /// <summary>
    /// 命中项超过清单上限时渲染短名清单与未列出条数
    /// </summary>
    [Test]
    public async Task CollectIgnoredRegistrations_BeyondLimit_RendersShortNamesAndTruncationNote()
    {
        var services = new ServiceCollection();
        foreach (var optionType in FurionHostSurfaceBoundary.HostSurfaceOptionTypes)
        {
            ((IList<ServiceDescriptor>)services).Add(ServiceDescriptor.Singleton(typeof(IConfigureOptions<>).MakeGenericType(optionType), new object()));
        }

        var listed = FurionHostSurfaceBoundary.CollectIgnoredRegistrations(services, 0, 16);
        var unlisted = FurionHostSurfaceBoundary.HostSurfaceOptionTypes.Length - 16;
        var body = FurionHostSurfaceBoundary.FormatIgnoredRegistrationList(listed, FurionHostSurfaceBoundary.HostSurfaceOptionTypes.Length);

        await Assert.That(unlisted > 0).IsTrue();
        await Assert.That(listed).Count().IsEqualTo(16);
        await Assert.That(listed).Contains("IConfigureOptions<MvcOptions>");
        await Assert.That(listed).All(name => !name.Contains("Version="));
        await Assert.That(body).Contains("\n        IConfigureOptions<MvcOptions>");
        await Assert.That(body).EndsWith($"        ... {unlisted} more not listed.");
    }

    /// <summary>
    /// 创建插件记录
    /// </summary>
    /// <param name="installPath">安装目录</param>
    /// <param name="entry">入口文件名</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord CreateRecord(string installPath, string entry, string pluginId) => new()
    {
        PluginId = pluginId,
        Manifest = TestHelpers.Manifest(pluginId),
        State = FurionPluginState.Enabled,
        InstallPath = installPath,
        InstalledAt = DateTimeOffset.UtcNow,
        Entry = entry
    };
}

/// <summary>
/// 测试用日志提供器，把格式化日志文本收进列表
/// </summary>
/// <remarks>
/// CreateLogger 产出挂同一个收集列表的记录器，多线程写入加锁。
/// 测试读 Sink 断言宿主面登记告警日志的文案与错误码。
/// </remarks>
/// <param name="Sink">日志文本收集目标</param>
internal sealed class CapturingLoggerProvider(List<string> Sink) : ILoggerProvider
{
    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new CapturingLogger(Sink);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <summary>
    /// 测试用日志记录器，把格式化文本追加到共享列表
    /// </summary>
    /// <remarks>
    /// IsEnabled 恒真，BeginScope 返回空，Log 用锁把 formatter 结果写进 Sink。
    /// 与提供器配合供测试断言告警日志。
    /// </remarks>
    /// <param name="Sink">日志文本收集目标</param>
    private sealed class CapturingLogger(List<string> Sink) : ILogger
    {
        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Sink)
            {
                Sink.Add(formatter(state, exception));
            }
        }
    }
}
