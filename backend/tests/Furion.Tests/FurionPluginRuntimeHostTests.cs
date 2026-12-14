// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules.Activation;
using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using System.Diagnostics.Metrics;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 插件运行时宿主测试
/// </summary>
/// <remarks>
/// 运行时宿主把插件装进独立装载上下文并启动。
/// 装载上下文是 .NET 隔离程序集的容器，卸载后程序集才能回收。
/// 覆盖激活、停用、端点注册、资源释放与装载上下文回收。
/// </remarks>
public sealed class FurionPluginRuntimeHostTests
{
    /// <summary>
    /// 验证有在途请求时停用会先暂停注册中心变更门
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_InFlightDrain_PausesChangeGate(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var record = CreateRecord(dir.Path);
        await graph.Host.ActivateAsync(record, cancellationToken);
        var handle = graph.Tracker.Register(record.PluginId, new DefaultHttpContext());
        var paused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pauseCalls = 0;
        graph.Host.SetChangeGatePause(_ =>
        {
            Interlocked.Increment(ref pauseCalls);
            paused.TrySetResult();
            return ValueTask.FromResult<IAsyncDisposable>(new NoopAsyncDisposable());
        });

        var deactivation = graph.Host.DeactivateAsync(record, cancellationToken: cancellationToken);
        await paused.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        graph.Tracker.Release(record.PluginId, handle);
        await deactivation;

        await Assert.That(Volatile.Read(ref pauseCalls)).IsEqualTo(1);
    }

    /// <summary>
    /// 验证排空等待期间被取消时不再卸载装载上下文并登记待重启
    /// </summary>
    /// <remarks>
    /// 释放未完成时取消，装载上下文必须保留到宿主重启。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_CanceledWhileAwaitingDrain_KeepsContextAndRegistersPending(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var record = CreateRecord(dir.Path);
        await graph.Host.ActivateAsync(record, cancellationToken);
        var pauseCalls = 0;
        graph.Host.SetChangeGatePause(_ =>
        {
            Interlocked.Increment(ref pauseCalls);
            throw new OperationCanceledException();
        });

        await Assert.That(() => graph.Host.DeactivateAsync(record, cancellationToken: cancellationToken)).Throws<OperationCanceledException>();

        var ledger = graph.Root.GetRequiredService<FurionPendingLedger>();
        await Assert.That(Volatile.Read(ref pauseCalls)).IsEqualTo(1);
        await Assert.That(ledger.GetRestarts().Any(restart => string.Equals(restart.PluginId, record.PluginId, StringComparison.Ordinal))).IsTrue();
    }

    /// <summary>
    /// 验证停用落进待重启档后重新启用被拒绝
    /// </summary>
    /// <remarks>
    /// 延迟停用必须登记装载上下文弱引用，否则重新启用会误判为可启用并装载第二份副本。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Disable_Deferred_PendingRestartBlocksEnable(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext();
        var loadContext = new AssemblyLoadContext("deferred-plugin-probe", isCollectible: true);
        var record = new FurionPluginRecord
        {
            PluginId = "deferred-plugin",
            Manifest = TestHelpers.Manifest("deferred-plugin"),
            State = FurionPluginState.Enabled,
            InstallPath = context.TempDirectory,
            InstalledAtUtc = DateTimeOffset.UtcNow
        };
        await context.Store.SaveAsync(record, cancellationToken);
        var pluginAssembly = loadContext.LoadFromAssemblyPath(Path.Combine(AppContext.BaseDirectory, "Furion.TestPlugin.dll"));
        context.Host.AssemblyResolver = _ => pluginAssembly;
        context.Host.DeactivateHook = plugin => context.Ledger.RegisterRestart(plugin.PluginId, plugin.Manifest.Version, FurionDefaults.PendingRestartReasonDisable);

        try
        {
            var disabled = await context.Registry.DisableAsync(record.PluginId, cancellationToken: cancellationToken);

            await Assert.That(disabled).HasSingleItem();
            var exception = await Assert.That(async () => { await context.Registry.EnableAsync(record.PluginId, cancellationToken: cancellationToken); }).ThrowsExactly<FurionPluginOperationException>();
            await Assert.That(exception!.Code).IsEqualTo(FurionDefaults.PluginEnablePendingRestartCode);
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证停用后清掉按插件标识键控的调用状态
    /// </summary>
    /// <remarks>
    /// 停滞标记与放弃计数都按插件标识键控，停用后必须归零，否则同标识重装会读到历史状态。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_ClearsKeyedInvocationState(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var record = CreateRecord(dir.Path);
        await graph.Host.ActivateAsync(record, cancellationToken);
        FurionInvocationStallMonitor.Enter(record.PluginId, DateTimeOffset.UtcNow);
        FurionAbandonedInvocationCensus.Increment(record.PluginId);

        await graph.Host.DeactivateAsync(record, cancellationToken: cancellationToken);

        await Assert.That(FurionInvocationStallMonitor.TryGetStall(record.PluginId, TimeSpan.Zero, TimeProvider.System, out _)).IsFalse();
        await Assert.That(FurionAbandonedInvocationCensus.Count(record.PluginId)).IsEqualTo(0);
    }

    /// <summary>
    /// 不执行任何清理的异步可释放对象
    /// </summary>
    private sealed class NoopAsyncDisposable : IAsyncDisposable
    {
        /// <inheritdoc />
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>
    /// 验证构造参数为空时抛出
    /// </summary>
    [Test]
    public async Task Constructor_NullArgs_Throw()
    {
        using var graph = await TestHost.Build();
        var root = graph.Root;
        var cross = graph.Cross;
        var bus = graph.Bus;
        var identityProvider = root.GetRequiredService<IFurionPluginIdentityProvider>();
        var loggerFactory = root.GetRequiredService<ILoggerFactory>();
        var options = root.GetRequiredService<FurionOptions>();
        var hub = graph.Hub;

        var exception = (await Assert.That(() => { new FurionPluginRuntimeHost(null!, cross, bus, identityProvider, loggerFactory, options, hub); }).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("services");
        var exception2 = (await Assert.That(() => { new FurionPluginRuntimeHost(root, null!, bus, identityProvider, loggerFactory, options, hub); }).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("crossPluginResolver");
        var exception3 = (await Assert.That(() => { new FurionPluginRuntimeHost(root, cross, null!, identityProvider, loggerFactory, options, hub); }).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("eventBus");
        var exception4 = (await Assert.That(() => { new FurionPluginRuntimeHost(root, cross, bus, null!, loggerFactory, options, hub); }).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception4.ParamName).IsEqualTo("identityProvider");
        var exception5 = (await Assert.That(() => { new FurionPluginRuntimeHost(root, cross, bus, identityProvider, null!, options, hub); }).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception5.ParamName).IsEqualTo("loggerFactory");
        var exception6 = (await Assert.That(() => { new FurionPluginRuntimeHost(root, cross, bus, identityProvider, loggerFactory, null!, hub); }).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception6.ParamName).IsEqualTo("options");
        var exception7 = (await Assert.That(() => { new FurionPluginRuntimeHost(root, cross, bus, identityProvider, loggerFactory, options, null!); }).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception7.ParamName).IsEqualTo("hub");
    }

    /// <summary>
    /// 验证插件 P/Invoke 触发装载上下文原生库探测
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_PluginPInvoke_ProbesUnmanagedLibraries(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var record = CreateRecord(dir.Path);
        await graph.Host.ActivateAsync(record, cancellationToken);
        try
        {
            var pluginType = graph.Host.GetAssembly(record.PluginId)!.GetType("Furion.TestPlugin.FurionTestPlugin", throwOnError: true)!;
            var result = pluginType.GetMethod("ProbeNativeCall")!.Invoke(null, null);
            await Assert.That(result).IsTypeOf<ulong>();
        }
        finally
        {
            await graph.Host.DeactivateAsync(record, cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证装载启动且与默认装载上下文隔离
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_LoadsAndStarts_Isolated(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var host = graph.Host;

        await host.ActivateAsync(CreateRecord(dir.Path), cancellationToken);

        await Assert.That(File.Exists(Path.Combine(AssemblyDirectoryOf(host), "started.txt"))).IsTrue();
        var assembly = host.GetAssembly("test-plugin");
        await Assert.That(assembly).IsNotNull();
        await Assert.That(AssemblyLoadContext.GetLoadContext(assembly)).IsNotEqualTo(AssemblyLoadContext.Default);
        await Assert.That(host.GetAssembly("unknown")).IsNull();
    }

    /// <summary>
    /// 验证重复激活幂等
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_SecondTime_IsNoop(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var host = graph.Host;
        var record = CreateRecord(dir.Path);

        await host.ActivateAsync(record, cancellationToken);
        File.Delete(Path.Combine(AssemblyDirectoryOf(host), "started.txt"));
        await host.ActivateAsync(record, cancellationToken);

        await Assert.That(File.Exists(Path.Combine(AssemblyDirectoryOf(host), "started.txt"))).IsFalse();
    }

    /// <summary>
    /// 验证根地址落点解析不出来时激活失败且不注册插件中间件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_UnresolvedHome_FailsWithoutAttachingMiddleware(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var record = CreateRecord(dir.Path);
        var unresolved = new FurionPluginRecord
        {
            PluginId = record.PluginId,
            Manifest = TestHelpers.Manifest("test-plugin", home: "/nope"),
            State = record.State,
            InstallPath = record.InstallPath,
            InstalledAtUtc = record.InstalledAtUtc,
            Entry = record.Entry
        };

        var exception = (await Assert.That(() => graph.Host.ActivateAsync(unresolved, cancellationToken))
            .ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginActivationFailedCode);
        await Assert.That(exception.Message).Contains("/nope");
        var table = graph.Root.GetRequiredService<FurionPluginPipelineTable>();
        await Assert.That(table.TryResolve(new PathString("/furion/test-plugin/ping"), out _)).IsFalse()
            .Because("a plugin whose home does not resolve must fail before its middleware is attached");
    }

    /// <summary>
    /// 验证按标识获取插件实例，未知标识为空
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetPlugin_ReturnsInstanceAndNullForUnknown(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var host = graph.Host;

        await host.ActivateAsync(CreateRecord(dir.Path), cancellationToken);

        await Assert.That(host.GetPlugin("test-plugin")).IsNotNull();
        await Assert.That(host.GetPlugin("missing")).IsNull();
    }

    /// <summary>
    /// 验证启动期取用自身服务走插件自有容器
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_PluginResolvingOwnServices_UsesPerPluginProvider(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var snippets = Path.Combine(directory, "snippets");
            Directory.CreateDirectory(snippets);
            File.WriteAllText(Path.Combine(snippets, "Plugin.cs"), """
                using System.Threading;
                using System.Threading.Tasks;
                using Furion;

                public sealed class ServiceProbePlugin : IFurionPlugin
                {
                    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
                    {
                        _ = context.Services.GetService(typeof(string));
                        return Task.CompletedTask;
                    }

                    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
                }
                """);
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            var entry = FurionTestPluginCompiler.Compile(directory, "service-probe", ["snippets/**"]);
            using var graph = await TestHost.Build();
            var record = CreateRecord(directory, entry);

            await graph.Host.ActivateAsync(record, cancellationToken);
            try
            {
                await Assert.That(graph.Host.GetPlugin("test-plugin")).IsNotNull();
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
    /// 验证选项配置挂死时激活在启动看门狗内失败且可继续停用
    /// </summary>
    /// <remarks>
    /// 插件配置回调阻塞必须由启动看门狗兜底，否则管理面会一起挂死。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_OptionsConfigureHangs_FailsWithinStartupTimeout(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var snippets = Path.Combine(directory, "snippets");
            Directory.CreateDirectory(snippets);
            File.WriteAllText(Path.Combine(snippets, "Plugin.cs"), """
                using System;
                using System.Threading;
                using System.Threading.Tasks;
                using Furion;
                using Furion.Modules;
                using Microsoft.Extensions.DependencyInjection;
                using Microsoft.Extensions.Options;

                public sealed class OptionsHangPlugin : IFurionPlugin
                {
                    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

                    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
                }

                public sealed class OptionsHangModule : IFurionModule
                {
                    public void ConfigureBuilder(FurionModuleBuilderContext context) =>
                        context.Services.AddSingleton<IOptions<HangOptions>, HangingOptions>();
                }

                public sealed class HangOptions;

                public sealed class HangingOptions : IOptions<HangOptions>
                {
                    public HangOptions Value
                    {
                        get
                        {
                            Thread.Sleep(TimeSpan.FromSeconds(30));
                            return new HangOptions();
                        }
                    }
                }
                """);
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            var entry = FurionTestPluginCompiler.Compile(directory, "options-hang", ["snippets/**"]);
            using var graph = await TestHost.Build(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions { StartupTimeout = TimeSpan.FromSeconds(1) }
            });
            var record = CreateRecord(directory, entry);
            var stopwatch = Stopwatch.StartNew();

            var activation = graph.Host.ActivateAsync(record, cancellationToken);
            var finished = await Task.WhenAny(activation, Task.Delay(TimeSpan.FromSeconds(10), cancellationToken));
            stopwatch.Stop();
            await Assert.That(ReferenceEquals(finished, activation)).IsTrue()
                .Because("a hanging options Configure must be cut off by the startup watchdog instead of blocking activation forever.");
            var exception = (await Assert.That(() => activation).ThrowsExactly<FurionPluginOperationException>())!;
            await Assert.That(exception.Code).IsEqualTo(FurionDefaults.WatchdogTimeoutCode);
            await Assert.That(stopwatch.Elapsed < TimeSpan.FromSeconds(10)).IsTrue();

            await graph.Host.DeactivateAsync(record, cancellationToken: cancellationToken).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证模块构建回调抛异常时报 <c>module.failed</c> 并带插件与模块标识
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_PluginModuleConfigureBuilderThrows_ReportsModuleFailed(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var snippets = Path.Combine(directory, "snippets");
            Directory.CreateDirectory(snippets);
            File.WriteAllText(Path.Combine(snippets, "Plugin.cs"), """
                using System;
                using System.Threading;
                using System.Threading.Tasks;
                using Furion;
                using Furion.Modules;

                public sealed class ThrowingPlugin : IFurionPlugin
                {
                    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

                    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
                }

                public sealed class ThrowingModule : IFurionModule
                {
                    public void ConfigureBuilder(FurionModuleBuilderContext context) =>
                        throw new InvalidOperationException("module-boom");
                }
                """);
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            var entry = FurionTestPluginCompiler.Compile(directory, "module-throws", ["snippets/**"]);
            using var graph = await TestHost.Build(new FurionOptions());
            var record = CreateRecord(directory, entry);

            var exception = (await Assert.That(() => graph.Host.ActivateAsync(record, cancellationToken))
                .ThrowsExactly<FurionModuleException>())!;

            await Assert.That(exception.Code).IsEqualTo(FurionModuleException.FailedCode);
            await Assert.That(exception.Message).Contains("test-plugin");
            await Assert.That(exception.Message).Contains("ThrowingModule");
            await Assert.That(exception.InnerException).IsTypeOf<InvalidOperationException>();
            await Assert.That(exception.InnerException!.Message).IsEqualTo("module-boom");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证托管服务启动失败且回滚停止也抛错时保留原始启动异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_HostedServiceStartAndStopThrow_PreservesStartFailure(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var snippets = Path.Combine(directory, "snippets");
            Directory.CreateDirectory(snippets);
            File.WriteAllText(Path.Combine(snippets, "Plugin.cs"), """
                using System;
                using System.Threading;
                using System.Threading.Tasks;
                using Furion;
                using Furion.Modules;
                using Microsoft.Extensions.DependencyInjection;
                using Microsoft.Extensions.Hosting;

                public sealed class HostedFailurePlugin : IFurionPlugin
                {
                    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

                    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
                }

                public sealed class HostedFailureModule : IFurionModule
                {
                    public void ConfigureBuilder(FurionModuleBuilderContext context) =>
                        context.Services.AddSingleton<IHostedService, FailingHostedService>();
                }

                public sealed class FailingHostedService : IHostedService
                {
                    public Task StartAsync(CancellationToken cancellationToken) => throw new InvalidOperationException("hosted start failed");

                    public Task StopAsync(CancellationToken cancellationToken) => throw new InvalidOperationException("hosted stop failed");
                }
                """);
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            var entry = FurionTestPluginCompiler.Compile(directory, "hosted-failure", ["snippets/**"]);
            using var graph = await TestHost.Build();

            var exception = (await Assert.That(() => graph.Host.ActivateAsync(CreateRecord(directory, entry), cancellationToken)).ThrowsExactly<InvalidOperationException>())!;

            await Assert.That(exception.Message).Contains("hosted start failed");
            await Assert.That(exception.Message).DoesNotContain("hosted stop failed");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证依赖缺失时装载回退默认上下文且激活失败不残留运行时
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_MissingDependency_FallsBackToDefaultContext(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var output = AppContext.BaseDirectory;
            File.Copy(Path.Combine(output, "Furion.TestPlugin.dll"), Path.Combine(directory, "Furion.TestPlugin.dll"));
            File.Copy(Path.Combine(output, "Furion.TestPlugin.deps.json"), Path.Combine(directory, "Furion.TestPlugin.deps.json"));
            using var graph = await TestHost.Build();

            var failure = (await Assert.That(() => graph.Host.ActivateAsync(CreateRecord(directory), cancellationToken)).ThrowsExactly<FileLoadException>())!;
            var pluginFailure = (await Assert.That(failure.InnerException).IsTypeOf<FurionPluginOperationException>())!;
            await Assert.That(pluginFailure.Code).IsEqualTo("plugin.assembly_load_failed");

            await Assert.That(graph.Host.GetAssembly("test-plugin")).IsNull();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证无 deps.json 时根目录私有依赖仍可解析装入
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_WithoutDeps_PrivateDependencyInRoot_Resolves(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var output = AppContext.BaseDirectory;
            File.Copy(Path.Combine(output, "Furion.TestPlugin.dll"), Path.Combine(directory, "Furion.TestPlugin.dll"));
            File.Copy(Path.Combine(output, "Furion.TestPlugin.Dependency.dll"), Path.Combine(directory, "Furion.TestPlugin.Dependency.dll"));
            using var graph = await TestHost.Build();
            var record = CreateRecord(directory);

            await graph.Host.ActivateAsync(record, cancellationToken);
            try
            {
                var assembly = graph.Host.GetAssembly("test-plugin");
                await Assert.That(assembly).IsNotNull();
                await Assert.That(AssemblyLoadContext.GetLoadContext(assembly)).IsNotEqualTo(AssemblyLoadContext.Default);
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
    /// 验证入口程序集缺失时抛出异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_MissingEntryAssembly_Throws(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        var host = graph.Host;

        await Assert.That(() => host.ActivateAsync(CreateRecord(Path.GetTempPath()), cancellationToken)).ThrowsExactly<FileNotFoundException>();
    }

    /// <summary>
    /// 验证启动失败传播且不残留运行时
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_StartFailure_PropagatesAndUntracks(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory(failMarker: true);

        await Assert.That(() => graph.Host.ActivateAsync(CreateRecord(dir.Path), cancellationToken)).ThrowsExactly<InvalidOperationException>();

        await Assert.That(graph.Host.GetAssembly("test-plugin")).IsNull();
    }

    /// <summary>
    /// 验证启动失败回滚后同名插件可重新激活
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_StartFailure_CanReactivateCleanly(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory(failMarker: true);
        var host = graph.Host;
        var dynamicServices = graph.Dynamic;
        var record = CreateRecord(dir.Path);

        await Assert.That(() => host.ActivateAsync(record, cancellationToken)).ThrowsExactly<InvalidOperationException>();
        await Assert.That(host.GetAssembly("test-plugin")).IsNull();

        File.Delete(Path.Combine(dir.Path, "fail-marker"));
        await host.ActivateAsync(record, cancellationToken);
        try
        {
            await Assert.That(host.GetAssembly("test-plugin")).IsNotNull();
            var self = (await Assert.That(dynamicServices.GetPluginService("test-plugin", typeof(IFurionPluginIdentityProvider))).IsTypeOf<FurionPluginIdentitySelfProvider>())!;
            await Assert.That(self.Get("test-plugin").PluginId).IsEqualTo("test-plugin");
        }
        finally
        {
            await host.DeactivateAsync(record, cancellationToken: cancellationToken);
        }

        await Assert.That(dynamicServices.GetPluginService("test-plugin", typeof(IFurionPluginIdentityProvider))).IsNull();
    }

    /// <summary>
    /// 验证激活失败回滚释放管理面契约归属
    /// </summary>
    /// <remarks>
    /// 管理面契约归属表按先到先得登记，失败插件占住的类型名必须交还。
    /// 交还后后续插件能重新取得同一契约的归属。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_StartFailure_ReleasesAdministrationContractOwnership(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build(configure: static services => services.AddSingleton<FurionPluginAdministrationBoundary>());
        using var dir = PreparePluginDirectory(failMarker: true);
        var boundary = graph.Root.GetRequiredService<FurionPluginAdministrationBoundary>();
        var contractType = typeof(IFurionPluginAdministration);
        var record = new FurionPluginRecord
        {
            PluginId = "test-plugin",
            Manifest = new FurionPluginManifest
            {
                Id = "test-plugin",
                Name = "test-plugin-name",
                Version = "1.0.0",
                Entry = "Furion.TestPlugin.dll",
                AdministrationContracts = [contractType.FullName!]
            },
            State = FurionPluginState.Enabled,
            InstallPath = dir.Path,
            InstalledAtUtc = DateTimeOffset.UtcNow,
            Entry = "Furion.TestPlugin.dll"
        };

        var initialBoundaryCount = boundary.Count;
        await Assert.That(() => graph.Host.ActivateAsync(record, cancellationToken)).ThrowsExactly<InvalidOperationException>();
        await Assert.That(boundary.Count).IsEqualTo(initialBoundaryCount);
        boundary.Register("next-plugin", [contractType.FullName!]);
        await Assert.That(boundary.IsProtectedFor("test-plugin", contractType)).IsTrue();
        await Assert.That(boundary.IsProtectedFor("next-plugin", contractType)).IsFalse();
    }

    /// <summary>
    /// 验证启动失败回滚清空插件的发现记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_StartFailure_RemovesDiscoveryRecords(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory(failMarker: true);
        var store = (FurionDiscoveryStore)graph.Root.GetRequiredService<IFurionDiscoveryStore>();
        await store.WriteAsync(new FurionDiscoveryRecord("test-plugin", FurionDiscoveryFamilyNames.Source, null, "Furion.TestPlugin", "Furion.TestPlugin", FurionDiscoveryDeclarationKind.Native, FurionDiscoveryStatus.Failed, FurionDefaults.DiscoveryDeclarationFailedCode, DateTimeOffset.UtcNow), cancellationToken);

        await Assert.That(() => graph.Host.ActivateAsync(CreateRecord(dir.Path), cancellationToken)).ThrowsExactly<InvalidOperationException>();

        var records = await store.QueryAsync(new FurionDiscoveryQuery(pluginId: "test-plugin", limit: 4096), cancellationToken);
        await Assert.That(records).IsEmpty();
    }

    /// <summary>
    /// 验证入口为空时不猜测程序集名并按固定错误码失败
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_EntryNull_FailsWithActivationError(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var host = graph.Host;
        var record = CreateRecord(dir.Path, entry: null);

        var exception = (await Assert.That(() => host.ActivateAsync(record, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginActivationFailedCode);
        await Assert.That(exception.Message).Contains("entry").WithComparison(StringComparison.OrdinalIgnoreCase);
        await Assert.That(File.Exists(Path.Combine(dir.Path, "started.txt"))).IsFalse();
    }

    /// <summary>
    /// 验证释放失败仅记录日志仍完成卸载
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_DisposeFailure_StillUnloads(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory(disposeFailMarker: true);
        var host = graph.Host;
        var record = CreateRecord(dir.Path);
        await host.ActivateAsync(record, cancellationToken);

        await host.DeactivateAsync(record, cancellationToken: cancellationToken);

        await Assert.That(host.GetAssembly("test-plugin")).IsNull();
    }

    /// <summary>
    /// 验证停用执行停止、释放与卸载
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_StopsDisposesAndUnloads(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var host = graph.Host;
        var record = CreateRecord(dir.Path);
        await host.ActivateAsync(record, cancellationToken);

        var assemblyDirectory = AssemblyDirectoryOf(host);
        await host.DeactivateAsync(record, cancellationToken: cancellationToken);

        await Assert.That(File.Exists(Path.Combine(assemblyDirectory, "stopped.txt"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(assemblyDirectory, "disposed.txt"))).IsTrue();
        await Assert.That(host.GetAssembly("test-plugin")).IsNull();
    }

    /// <summary>
    /// 验证停用先取消归属插件的全部在途请求
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_CancelsInFlightRequests(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var host = graph.Host;
        var tracker = graph.Tracker;
        var record = CreateRecord(dir.Path);
        await host.ActivateAsync(record, cancellationToken);
        var handle = tracker.Register(record.PluginId, new DefaultHttpContext());

        await host.DeactivateAsync(record, cancellationToken: cancellationToken);

        await Assert.That(handle.Cancellation.Token).IsCancellationRequested();
        await Assert.That(tracker.Count(record.PluginId)).IsEqualTo(0);
        await Assert.That(host.GetAssembly(record.PluginId)).IsNull();
        handle.Cancellation.Dispose();
    }

    /// <summary>
    /// 验证停用后装载上下文可被回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_ReleasesContextForCollection(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var host = graph.Host;
        var record = CreateRecord(dir.Path);
        await host.ActivateAsync(record, cancellationToken);

        var weak = CreateContextWeakReference(host);

        await host.DeactivateAsync(record, cancellationToken: cancellationToken);

        await TestHelpers.WaitForUnloadAsync(weak, cancellationToken: cancellationToken);

        await Assert.That(weak.IsAlive).IsFalse();
    }

    /// <summary>
    /// 验证未装载时停用为空操作
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_NotLoaded_IsNoop(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();

        await graph.Host.DeactivateAsync(CreateRecord(dir.Path), cancellationToken: cancellationToken);

        await Assert.That(graph.Host.GetAssembly("test-plugin")).IsNull();
    }

    /// <summary>
    /// 验证停止失败仍释放并卸载
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_StopFailure_StillDisposesAndUnloads(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory(stopFailMarker: true);
        var host = graph.Host;
        var record = CreateRecord(dir.Path);
        await host.ActivateAsync(record, cancellationToken);

        var assemblyDirectory = AssemblyDirectoryOf(host);
        await host.DeactivateAsync(record, cancellationToken: cancellationToken);

        await Assert.That(File.Exists(Path.Combine(assemblyDirectory, "disposed.txt"))).IsTrue();
        await Assert.That(host.GetAssembly("test-plugin")).IsNull();
    }

    /// <summary>
    /// 验证停止与释放同时失败时仍卸载并回收装载上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_StopAndDisposeBothFail_StillUnloadsAndCollects(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory(stopFailMarker: true, disposeFailMarker: true);
        var host = graph.Host;
        var record = CreateRecord(dir.Path);
        await host.ActivateAsync(record, cancellationToken);

        var weak = CreateContextWeakReference(host);
        await host.DeactivateAsync(record, cancellationToken: cancellationToken);

        await Assert.That(host.GetAssembly("test-plugin")).IsNull();
        await TestHelpers.WaitForUnloadAsync(weak, cancellationToken: cancellationToken);

        await Assert.That(weak.IsAlive).IsFalse();
    }

    /// <summary>
    /// 验证运行期 Minimal API 端点随激活注册与停用移除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActivateAndDeactivate_ManageMinimalApiEndpoints(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var host = graph.Host;
        var source = graph.EndpointSource;
        var record = CreateRecord(dir.Path);

        await host.ActivateAsync(record, cancellationToken);
        var endpoint = (await Assert.That(source.Endpoints).HasSingleItem())!;
        await Assert.That(((RouteEndpoint)endpoint).RoutePattern.RawText).IsEqualTo("/furion/test-plugin/furion-test-hello");
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        app.Run(context => endpoint.RequestDelegate!(context));
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        try
        {
            using var client = new HttpClient();
            var response = await client.GetAsync(app.Urls.First() + "/furion/test-plugin/furion-test-hello", cancellationToken);
            await Assert.That(await response.Content.ReadAsStringAsync(cancellationToken)).Contains("\"hello\"");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }

        await host.DeactivateAsync(record, cancellationToken: cancellationToken);
        await Assert.That(source.Endpoints).IsEmpty();
    }

    /// <summary>
    /// 验证激活注册应用部件与停用移除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActivateAndDeactivate_ManageApplicationParts(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var host = graph.Host;
        var manager = graph.PartManager;
        var record = CreateRecord(dir.Path);

        await host.ActivateAsync(record, cancellationToken);
        await Assert.That(manager.ApplicationParts).Contains(part => part.Name == "Furion.TestPlugin");

        await host.DeactivateAsync(record, cancellationToken: cancellationToken);
        await Assert.That(manager.ApplicationParts).DoesNotContain(part => part.Name == "Furion.TestPlugin");
    }

    /// <summary>
    /// 验证激活补齐自指身份提供器并随停用摘除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_RegistersSelfIdentityProvider(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var host = graph.Host;
        var dynamicServices = graph.Dynamic;
        var record = CreateRecord(dir.Path);

        await host.ActivateAsync(record, cancellationToken);
        try
        {
            var self = (await Assert.That(dynamicServices.GetPluginService("test-plugin", typeof(IFurionPluginIdentityProvider))).IsTypeOf<FurionPluginIdentitySelfProvider>())!;
            await Assert.That(self.Get("test-plugin").PluginId).IsEqualTo("test-plugin");
            var exception = (await Assert.That(() => self.Get("other-plugin")).ThrowsExactly<FurionPluginIdentityAttributionException>())!;
            await Assert.That(exception.Code).IsEqualTo("plugin.identity_attribution_denied");
            await Assert.That(() => self.Get(" ")).ThrowsExactly<ArgumentException>();
        }
        finally
        {
            await host.DeactivateAsync(record, cancellationToken: cancellationToken);
        }

        await Assert.That(dynamicServices.GetPluginService("test-plugin", typeof(IFurionPluginIdentityProvider))).IsNull();
    }

    /// <summary>
    /// 验证身份提供器非大脑实现时回退直接构造
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_CustomIdentityProvider_FallsBackToDirectIdentity(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build(configure: static services => services.AddSingleton<IFurionPluginIdentityProvider>(new ForeignIdentityProvider()));
        using var dir = PreparePluginDirectory();
        var host = graph.Host;
        var record = CreateRecord(dir.Path);

        await host.ActivateAsync(record, cancellationToken);
        await Assert.That(host.GetPlugin("test-plugin")).IsNotNull();
        await host.DeactivateAsync(record, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// 验证卸载按资源、模块与入口的顺序释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_DisposesResourcesModulesAndEntryInOrder(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var host = graph.Host;
        var record = CreateRecord(dir.Path);

        await host.ActivateAsync(record, cancellationToken);
        var assemblyDirectory = AssemblyDirectoryOf(host);
        await host.DeactivateAsync(record, cancellationToken: cancellationToken);

        var marker = Path.Combine(assemblyDirectory, "sequence-marker.txt");
        await Assert.That(File.Exists(marker)).IsTrue();
        await Assert.That(File.ReadAllText(marker)).IsEqualTo("resource;module;entry;container;");
    }

    /// <summary>
    /// 验证启动失败时原始异常照常传播
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_StartupFailure_DisposesResourcesAndRethrows(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        File.WriteAllText(Path.Combine(dir.Path, "fail-marker"), "x");
        File.WriteAllText(Path.Combine(dir.Path, "resource-cancel-marker"), "x");
        var host = graph.Host;
        var record = CreateRecord(dir.Path);

        await Assert.That(() => host.ActivateAsync(record, cancellationToken)).ThrowsExactly<InvalidOperationException>();
    }

    /// <summary>
    /// 验证开发模式从输出目录装载程序集
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActivateDeveloper_LoadsFromOutputDirectory(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var host = graph.Host;
        var record = CreateRecord(dir.Path);

        await host.ActivateDeveloperAsync(record, cancellationToken);
        try
        {
            var assembly = host.GetAssembly("test-plugin")!;
            await Assert.That(Path.GetDirectoryName(assembly.Location)!).StartsWith(dir.Path);
            await Assert.That(File.Exists(Path.Combine(dir.Path, "started.txt"))).IsTrue();
        }
        finally
        {
            await host.DeactivateAsync(record, cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证入口程序集从安装目录装载
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_LoadsFromInstallDirectory(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var host = graph.Host;
        var record = CreateRecord(dir.Path);

        await host.ActivateAsync(record, cancellationToken);
        try
        {
            var assemblyDirectory = Path.GetDirectoryName(host.GetAssembly("test-plugin")!.Location)!;
            await Assert.That(Path.GetFullPath(assemblyDirectory)).IsEqualTo(Path.GetFullPath(dir.Path));
            await Assert.That(File.Exists(Path.Combine(dir.Path, "Furion.TestPlugin.dll"))).IsTrue();
        }
        finally
        {
            await host.DeactivateAsync(record, cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证安装目录可在装载上下文回收前删除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_BeforeContextCollection_InstallDirectoryDeletes(CancellationToken cancellationToken)
    {
        using var graph = await TestHost.Build();
        using var dir = PreparePluginDirectory();
        var host = graph.Host;
        var record = CreateRecord(dir.Path);
        var assemblyReference = await CycleAndReferenceAssembly(host, record, cancellationToken);
        await Task.Yield();
        TestHelpers.TryDeleteDirectory(dir.Path, wait: true);
        await Assert.That(Directory.Exists(dir.Path)).IsFalse();

        TestHelpers.WaitForCollection(assemblyReference);
        await Assert.That(assemblyReference.IsAlive).IsFalse();
    }

    /// <summary>
    /// 验证同步启动挂死时看门狗超时放弃且宿主存活
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_SynchronousStartupHang_WatchdogTimesOutAndHostSurvives(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(directory, "snippets"));
            File.WriteAllText(Path.Combine(directory, "snippets", "Plugin.cs"), """
using System.Threading;
using System.Threading.Tasks;
using Furion;

public sealed class StartupHangPlugin : IFurionPlugin
{
    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
    {
        Thread.Sleep(5_000);
        return Task.CompletedTask;
    }

    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
""");
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            var entry = FurionTestPluginCompiler.Compile(directory, "startup-hang", ["snippets/**"]);

            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    StartupTimeout = TimeSpan.FromSeconds(1)
                }
            };
            using var graph = await TestHost.Build(options);
            var record = CreateRecord(directory, entry);
            var stopwatch = Stopwatch.StartNew();

            var exception = (await Assert.That(() => graph.Host.ActivateAsync(record, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;
            stopwatch.Stop();

            await Assert.That(exception.Message).Contains("startup").WithComparison(StringComparison.OrdinalIgnoreCase);
            await Assert.That(stopwatch.Elapsed < TimeSpan.FromSeconds(15)).IsTrue().Because($"Synchronous hang was not abandoned by the configured 1s watchdog: {stopwatch.Elapsed}");
            await Assert.That(graph.Host.GetAssembly("test-plugin")).IsNull();
            var failure = graph.Host.ConsumeActivationAttempt("test-plugin");
            await Assert.That(failure).IsNotNull();
            await Assert.That(failure!.UnloadDeferred).IsTrue().Because("a watchdog timeout must defer load-context reclamation until the host restarts.");

            var quarantined = (await Assert.That(() => graph.Host.ActivateAsync(record, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;
            await Assert.That(quarantined.Message).Contains("quarantined").WithComparison(StringComparison.OrdinalIgnoreCase);
            await Assert.That(graph.Host.GetAssembly("test-plugin")).IsNull();

            using var healthy = PreparePluginDirectory();
            var survivorGraph = await TestHost.Build();
            await survivorGraph.Host.ActivateAsync(CreateRecord(healthy.Path), cancellationToken);
            await Assert.That(survivorGraph.Host.GetAssembly("test-plugin")).IsNotNull();
            await survivorGraph.Host.DeactivateAsync(CreateRecord(healthy.Path), cancellationToken: cancellationToken);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证入口构造挂死时装载超时放弃且拒绝二次装载
    /// </summary>
    /// <remarks>
    /// 隔离后再次激活必须直接拒绝，否则会从同一目录装出第二份副本。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_ConstructorHang_QuarantinesAndBlocksSecondLoad(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(directory, "snippets"));
            File.WriteAllText(Path.Combine(directory, "snippets", "Plugin.cs"), """
using System.Threading;
using System.Threading.Tasks;
using Furion;

public sealed class ConstructorHangPlugin : IFurionPlugin
{
    public ConstructorHangPlugin() => Thread.Sleep(5_000);

    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
""");
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            var entry = FurionTestPluginCompiler.Compile(directory, "constructor-hang", ["snippets/**"]);

            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    StartupTimeout = TimeSpan.FromSeconds(1)
                }
            };
            using var graph = await TestHost.Build(options);
            var record = CreateRecord(directory, entry);
            var stopwatch = Stopwatch.StartNew();

            await Assert.That(() => graph.Host.ActivateAsync(record, cancellationToken)).ThrowsExactly<FurionPluginOperationException>();
            stopwatch.Stop();

            await Assert.That(stopwatch.Elapsed < TimeSpan.FromSeconds(15)).IsTrue().Because($"Constructor hang was not abandoned by the configured 1s watchdog: {stopwatch.Elapsed}");
            await Assert.That(graph.Host.GetAssembly("test-plugin")).IsNull();
            var failure = graph.Host.ConsumeActivationAttempt("test-plugin");
            await Assert.That(failure).IsNotNull();
            await Assert.That(failure!.UnloadDeferred).IsTrue().Because("a constructor watchdog timeout must defer load-context reclamation until the host restarts.");

            var quarantined = (await Assert.That(() => graph.Host.ActivateAsync(record, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;
            await Assert.That(quarantined.Message).Contains("quarantined").WithComparison(StringComparison.OrdinalIgnoreCase);
            await Assert.That(graph.Host.GetAssembly("test-plugin")).IsNull();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证隔离态插件再次激活被拒绝并返回隔离专用错误码
    /// </summary>
    /// <remarks>
    /// 看门狗超时放弃的插件在宿主重启前保持隔离。
    /// 隔离期的再次激活必须报隔离专用码，不能与普通激活失败共用码。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_QuarantinedPlugin_FailsWithQuarantinedCode(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(directory, "snippets"));
            File.WriteAllText(Path.Combine(directory, "snippets", "Plugin.cs"), """
using System.Threading;
using System.Threading.Tasks;
using Furion;

public sealed class QuarantinedHangPlugin : IFurionPlugin
{
    public QuarantinedHangPlugin() => Thread.Sleep(5_000);

    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
""");
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            var entry = FurionTestPluginCompiler.Compile(directory, "quarantined-hang", ["snippets/**"]);

            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    StartupTimeout = TimeSpan.FromSeconds(1)
                }
            };
            using var graph = await TestHost.Build(options);
            var record = CreateRecord(directory, entry);

            await Assert.That(() => graph.Host.ActivateAsync(record, cancellationToken)).ThrowsExactly<FurionPluginOperationException>();
            await Assert.That(graph.Host.IsQuarantined("test-plugin")).IsTrue();

            var exception = (await Assert.That(() => graph.Host.ActivateAsync(record, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

            await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginActivationQuarantinedCode);
            await Assert.That(exception.Message).Contains("quarantined").WithComparison(StringComparison.OrdinalIgnoreCase);
            await Assert.That(graph.Host.GetAssembly("test-plugin")).IsNull();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证启动通知提供者挂死时激活限时失败并进入隔离
    /// </summary>
    /// <remarks>
    /// 启动通知由插件代码提供，挂死必须按激活失败处理，不能占住生命周期门。
    /// 超时后插件进入隔离态，装载上下文保留到宿主重启。
    /// 用例给激活等待另设 10 秒上限，看门狗未覆盖时按超时判失败。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_StartupNoticeProviderHangs_FailsBoundedAndQuarantines(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(directory, "snippets"));
            File.WriteAllText(Path.Combine(directory, "snippets", "Plugin.cs"), """
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Furion;
using Microsoft.Extensions.DependencyInjection;

public sealed class StartupNoticeHangPlugin : IFurionPlugin
{
    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
}

public sealed class StartupNoticeHangModule : IFurionModule
{
    public void ConfigureBuilder(FurionModuleBuilderContext context) =>
        context.Services.AddSingleton<IFurionStartupNoticeProvider, HangingStartupNoticeProvider>();
}

public sealed class HangingStartupNoticeProvider : IFurionStartupNoticeProvider
{
    public IEnumerable<string> GetStartupNotices()
    {
        Thread.Sleep(Timeout.Infinite);
        return ["hanging startup notice"];
    }
}
""");
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            var entry = FurionTestPluginCompiler.Compile(directory, "startup-notice-hang", ["snippets/**"]);

            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    StartupTimeout = TimeSpan.FromSeconds(1)
                }
            };
            using var graph = await TestHost.Build(options, configure: static services => services.AddSingleton<FurionStartupNoticeCollector>());
            var record = CreateRecord(directory, entry);
            var stopwatch = Stopwatch.StartNew();

            var exception = (await Assert.That(() => graph.Host.ActivateAsync(record, cancellationToken).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;
            stopwatch.Stop();

            await Assert.That(exception.Code).IsEqualTo(FurionDefaults.WatchdogTimeoutCode);
            await Assert.That(stopwatch.Elapsed < TimeSpan.FromSeconds(15)).IsTrue().Because($"The hanging startup notice provider was not bounded by the configured 1s watchdog: {stopwatch.Elapsed}");
            await Assert.That(graph.Host.IsQuarantined("test-plugin")).IsTrue();
            var failure = graph.Host.ConsumeActivationAttempt("test-plugin");
            await Assert.That(failure).IsNotNull();
            await Assert.That(failure!.UnloadDeferred).IsTrue().Because("A startup notice watchdog timeout must defer load-context reclamation until the host restarts.");

            var quarantined = (await Assert.That(() => graph.Host.ActivateAsync(record, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;
            await Assert.That(quarantined.Message).Contains("quarantined").WithComparison(StringComparison.OrdinalIgnoreCase);
            await Assert.That(graph.Host.GetAssembly("test-plugin")).IsNull();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证仅实现同步 IDisposable 的入口停用时被释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_SynchronousDisposableEntry_IsDisposed(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(directory, "snippets"));
            File.WriteAllText(Path.Combine(directory, "snippets", "Plugin.cs"), """
using System;
using System.Threading;
using System.Threading.Tasks;
using Furion;

public sealed class SyncDisposablePlugin : IFurionPlugin, IDisposable
{
    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public void Dispose()
    {
        var installDirectory = System.IO.Path.GetDirectoryName(GetType().Assembly.Location)!;
        System.IO.File.WriteAllText(System.IO.Path.Combine(installDirectory, "sync-disposed.txt"), "x");
    }
}
""");
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            var entry = FurionTestPluginCompiler.Compile(directory, "sync-disposable", ["snippets/**"]);

            using var graph = await TestHost.Build();
            var record = CreateRecord(directory, entry);
            await graph.Host.ActivateAsync(record, cancellationToken);

            await graph.Host.DeactivateAsync(record, cancellationToken: cancellationToken);

            await Assert.That(File.Exists(Path.Combine(directory, "sync-disposed.txt"))).IsTrue();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证后台持续抛异常的插件停用后可回收且不留装载上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_BackgroundExceptionStorm_DeactivatesAndUnloadsCleanly(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(directory, "snippets"));
            File.WriteAllText(Path.Combine(directory, "snippets", "Plugin.cs"), """
using System;
using System.Threading;
using System.Threading.Tasks;
using Furion;

public sealed class BackgroundStormPlugin : IFurionPlugin
{
    public static int Iterations;
    private CancellationTokenSource? _cts;
    private Task? _loop;

    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _loop = Task.Run(async () =>
        {
            while (!_cts!.IsCancellationRequested)
            {
                Interlocked.Increment(ref Iterations);
                try
                {
                    throw new InvalidOperationException("Fault injection: background storm.");
                }
                catch
                {
                }

                try
                {
                    await Task.Delay(5, _cts.Token);
                }
                catch (OperationCanceledException)
                {
                }
            }
        });
        return Task.CompletedTask;
    }

    public async Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
    {
        _cts?.Cancel();
        if (_loop is not null)
        {
            await _loop.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        }
    }
}
""");
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            var entry = FurionTestPluginCompiler.Compile(directory, "background-storm", ["snippets/**"]);

            using var graph = await TestHost.Build();
            var host = graph.Host;
            var record = CreateRecord(directory, entry);
            await host.ActivateAsync(record, cancellationToken);
            await Assert.That(host.GetAssembly("test-plugin")).IsNotNull();

            await TestWait.WaitUntilAsync(
                () =>
                {
                    var plugin = host.GetPlugin("test-plugin");
                    return plugin is not null && (int)plugin.GetType().GetField("Iterations")!.GetValue(null)! >= 2;
                },
                TimeSpan.FromSeconds(5),
                cancellationToken);

            await Assert.That(host.GetPlugin("test-plugin")).IsNotNull();

            var weak = CreateContextWeakReference(host);
            await host.DeactivateAsync(record, cancellationToken: cancellationToken);

            await TestHelpers.WaitForUnloadAsync(weak, cancellationToken: cancellationToken);

            await Assert.That(weak.IsAlive).IsFalse();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证开发模式装载输出目录程序集、符号与源文件删除
    /// </summary>
    [Test]
    public async Task DeveloperLoad_LoadsFromOutput_AdjacentSymbols()
    {
        using var source = new TempPluginDirectory(TestHelpers.CreateTempDirectory());

        var output = AppContext.BaseDirectory;
        foreach (var file in new[] { "Furion.TestPlugin.dll", "Furion.TestPlugin.pdb", "Furion.TestPlugin.deps.json", "Furion.TestPlugin.Dependency.dll", "Furion.TestPlugin.Dependency.pdb" })
        {
            var from = Path.Combine(output, file);
            if (File.Exists(from))
            {
                File.Copy(from, Path.Combine(source.Path, file));
            }
        }

        AssemblyLoadContext? loadContext = null;
        try
        {
            var loaded = FurionPluginAssemblyLoader.Load("symbol-plugin", source.Path, "Furion.TestPlugin.dll");
            loadContext = loaded.LoadContext;

            var expectedLocation = Path.GetFullPath(Path.Combine(source.Path, "Furion.TestPlugin.dll"));
            await Assert.That(string.Equals(expectedLocation, Path.GetFullPath(loaded.Assembly.Location), StringComparison.OrdinalIgnoreCase)).IsTrue().Because($"Developer plugin location must be restored to {expectedLocation}, actual {loaded.Assembly.Location}.");
            var symbolsPath = Path.ChangeExtension(expectedLocation, ".pdb");
            await Assert.That(File.Exists(symbolsPath)).IsTrue().Because("PDB must sit next to the streamed plugin assembly.");

            File.Delete(expectedLocation);
            File.Delete(symbolsPath);
            await Assert.That(File.Exists(expectedLocation)).IsFalse();
            await Assert.That(File.Exists(symbolsPath)).IsFalse();
        }
        finally
        {
            loadContext?.Unload();
        }
    }

    /// <summary>
    /// 创建装载上下文弱引用
    /// </summary>
    /// <param name="host">运行时宿主</param>
    /// <returns>装载上下文弱引用</returns>
    private static WeakReference CreateContextWeakReference(FurionPluginRuntimeHost host) => new(AssemblyLoadContext.GetLoadContext(host.GetAssembly("test-plugin")!)!);

    /// <summary>
    /// 取已激活插件入口程序集所在目录
    /// </summary>
    /// <param name="host">运行时宿主</param>
    /// <returns>插件程序集目录路径</returns>
    private static string AssemblyDirectoryOf(FurionPluginRuntimeHost host) => Path.GetDirectoryName(host.GetAssembly("test-plugin")!.Location)!;

    /// <summary>
    /// 激活后停用并返回入口程序集弱引用
    /// </summary>
    /// <remarks>
    /// 禁止内联，方法内不保留局部强引用。
    /// </remarks>
    /// <param name="host">运行时宿主</param>
    /// <param name="record">插件记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>入口程序集弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> CycleAndReferenceAssembly(FurionPluginRuntimeHost host, FurionPluginRecord record, CancellationToken cancellationToken)
    {
        await host.ActivateAsync(record, cancellationToken);
        var assembly = host.GetAssembly(record.PluginId);
        await host.DeactivateAsync(record, cancellationToken: cancellationToken);
        return new WeakReference(assembly);
    }

    /// <summary>
    /// 验证激活被取消时不留下失败装载记录
    /// </summary>
    /// <remarks>
    /// 取消不算失败，不得留下失败装载记录。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActivationCanceled_ConsumesAttemptRecord(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var snippets = Path.Combine(directory, "snippets");
            Directory.CreateDirectory(snippets);
            File.WriteAllText(Path.Combine(snippets, "Plugin.cs"), """
                using System;
                using System.Threading;
                using System.Threading.Tasks;
                using Furion;

                public sealed class HangingStartPlugin : IFurionPlugin
                {
                    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
                        => Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);

                    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
                }
                """);
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            var entry = FurionTestPluginCompiler.Compile(directory, "cancel-test", ["snippets/**"]);
            using var graph = await TestHost.Build();
            var record = CreateRecord(directory, entry);
            using var activationCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            activationCancellation.CancelAfter(TimeSpan.FromMilliseconds(200));

            await Assert.That(() => graph.Host.ActivateAsync(record, activationCancellation.Token)).Throws<OperationCanceledException>();

            await Assert.That(graph.Host.ConsumeActivationAttempt(record.PluginId)).IsNull()
                .Because("a canceled activation is not a failed attempt and must not leave a record behind");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证待重启登记记录装载上下文未回收指标
    /// </summary>
    [Test]
    public async Task RecordUnloadRestartPending_RecordsLeakedMetric()
    {
        var total = 0;
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (instrument.Meter.Name == FurionMetrics.MeterName
                    && instrument.Name == "furion.plugin.unload_context_leaked")
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            }
        };
        listener.SetMeasurementEventCallback<int>((_, measurement, _, _) => Interlocked.Add(ref total, measurement));
        listener.Start();

        FurionPluginRuntimeHost.RecordUnloadRestartPending(FurionDefaults.PendingRestartReasonUpgrade);
        await Assert.That(total).IsEqualTo(0)
            .Because("an upgrade restart does not mean the unload context stayed alive");
        FurionPluginRuntimeHost.RecordUnloadRestartPending(FurionDefaults.PendingRestartReasonUnload);
        FurionPluginRuntimeHost.RecordUnloadRestartPending(FurionDefaults.PendingRestartReasonDisable);
        await Assert.That(total).IsEqualTo(2);
    }

    /// <summary>
    /// 验证缓存驱逐不完整时不请求卸载
    /// </summary>
    /// <remarks>
    /// 驱逐不完整时宿主无法判定装载上下文可安全释放，插件登记待重启并保留运行时。
    /// </remarks>
    [Test]
    public async Task IncompleteCacheEviction_DoesNotRequestUnload()
    {
        await Assert.That(FurionPluginRuntimeHost.ShouldUnloadAfterIncompleteEviction(true)).IsFalse()
            .Because("an incomplete cache eviction must keep the runtime until the host restarts instead of requesting unload");
        await Assert.That(FurionPluginRuntimeHost.ShouldUnloadAfterIncompleteEviction(false)).IsTrue();
    }

    /// <summary>
    /// 创建插件记录
    /// </summary>
    /// <param name="installPath">安装目录</param>
    /// <param name="entry">入口文件名，默认 Furion.TestPlugin.dll</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord CreateRecord(string installPath, string? entry = "Furion.TestPlugin.dll") => new()
    {
        PluginId = "test-plugin",
        Manifest = TestHelpers.Manifest("test-plugin"),
        State = FurionPluginState.Enabled,
        InstallPath = installPath,
        InstalledAtUtc = DateTimeOffset.UtcNow,
        Entry = entry
    };

    /// <summary>
    /// 准备插件安装目录
    /// </summary>
    /// <param name="failMarker">是否创建启动失败标记，默认假</param>
    /// <param name="stopFailMarker">是否创建停止失败标记，默认假</param>
    /// <param name="entryAssembly">入口程序集文件名，默认 Furion.TestPlugin.dll</param>
    /// <param name="disposeFailMarker">是否创建释放失败标记，默认假</param>
    /// <returns>临时目录</returns>
    private static TempPluginDirectory PreparePluginDirectory(bool failMarker = false, bool stopFailMarker = false, string entryAssembly = "Furion.TestPlugin.dll", bool disposeFailMarker = false)
    {
        var directory = TestHelpers.CreateTempDirectory();
        var output = AppContext.BaseDirectory;
        File.Copy(Path.Combine(output, "Furion.TestPlugin.dll"), Path.Combine(directory, "Furion.TestPlugin.dll"));
        File.Copy(Path.Combine(output, "Furion.TestPlugin.deps.json"), Path.Combine(directory, "Furion.TestPlugin.deps.json"));
        File.Copy(Path.Combine(output, "Furion.TestPlugin.Dependency.dll"), Path.Combine(directory, "Furion.TestPlugin.Dependency.dll"));
        if (entryAssembly != "Furion.TestPlugin.dll")
        {
            File.Copy(Path.Combine(output, entryAssembly), Path.Combine(directory, entryAssembly));
        }

        if (failMarker)
        {
            File.WriteAllText(Path.Combine(directory, "fail-marker"), "x");
        }

        if (stopFailMarker)
        {
            File.WriteAllText(Path.Combine(directory, "stop-fail-marker"), "x");
        }

        if (disposeFailMarker)
        {
            File.WriteAllText(Path.Combine(directory, "dispose-fail-marker"), "x");
        }

        return new TempPluginDirectory(directory);
    }

    /// <summary>
    /// 测试插件临时目录的释放句柄
    /// </summary>
    /// <remarks>
    /// 目录里放复制出来的测试插件程序集。
    /// 释放时递归删除整个目录。
    /// 删除被占用或无权限时静默跳过，不抛异常。
    /// </remarks>
    /// <param name="Path">目录路径</param>
    private sealed record TempPluginDirectory(string Path) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose()
        {
            try
            {
                TestHelpers.TryDeleteDirectory(Path, wait: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>
    /// 插件身份提供器的外部假实现
    /// </summary>
    /// <remarks>
    /// 不使用大脑自带的身份提供器。
    /// 按插件标识返回对应的外部身份对象。
    /// </remarks>
    private sealed class ForeignIdentityProvider : IFurionPluginIdentityProvider
    {
        /// <inheritdoc />
        public IFurionPluginIdentity Get(string pluginId) => new ForeignIdentity(pluginId);
    }

    /// <summary>
    /// 外部身份提供器给出的插件身份假实现
    /// </summary>
    /// <remarks>
    /// 挂载槽位是插件对外暴露 HTTP 路由的固定位置，固定为 Plugin。
    /// 公开前缀是插件路由的 URL 前缀，为 /furion/ 加插件标识。
    /// 始终视为已安装，清单与基路径为空。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    private sealed class ForeignIdentity(string pluginId) : IFurionPluginIdentity
    {
        /// <inheritdoc />
        public string PluginId => pluginId;

        /// <inheritdoc />
        public FurionPluginMountSlot Mount => FurionPluginMountSlot.Plugin;

        /// <inheritdoc />
        public string? BasePath => null;

        /// <inheritdoc />
        public string PublicPrefix => "/furion/" + pluginId;

        /// <inheritdoc />
        public bool IsInstalled => true;

        /// <inheritdoc />
        public FurionPluginManifest? Manifest => null;
    }

    /// <summary>
    /// 验证退役归因先读取废弃调用数再清空
    /// </summary>
    [Test]
    public async Task DrainAbandonedInvocationCount_ReadsBeforeClearing()
    {
        var pluginId = "drain-" + Guid.NewGuid().ToString("N");
        FurionAbandonedInvocationCensus.Increment(pluginId);
        FurionAbandonedInvocationCensus.Increment(pluginId);
        try
        {
            var count = FurionPluginRuntimeHost.DrainAbandonedInvocationCount(pluginId);

            await Assert.That(count).IsEqualTo(2)
                .Because("retirement must attribute the in-flight abandoned invocations before clearing the census");
            await Assert.That(FurionAbandonedInvocationCensus.Count(pluginId)).IsEqualTo(0);
        }
        finally
        {
            FurionAbandonedInvocationCensus.Clear(pluginId);
        }
    }
}
