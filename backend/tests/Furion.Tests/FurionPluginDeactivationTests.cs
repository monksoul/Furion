// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 插件运行时宿主停用路径的测试
/// </summary>
/// <remarks>
/// 覆盖缓存锚点未清完时的装载上下文卸载。
/// 覆盖生命周期门等待超时的错误码。
/// 覆盖卸载后门闩表不残留条目。
/// </remarks>
public sealed class FurionPluginDeactivationTests
{
    /// <summary>
    /// 验证缓存锚点未在预算内清完时不卸载装载上下文并登记待重启
    /// </summary>
    /// <remarks>
    /// 锚点超时仍持有装载上下文时强行卸载会让回收注定失败，日志与真实状态矛盾。
    /// 保留装载上下文并登记待重启，由下一次宿主启动清空进程级缓存。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_IncompleteCacheEviction_KeepsLoadContextAndRegistersRestart(CancellationToken cancellationToken)
    {
        using var graph = await HostGraph.Build(configure: static services =>
        {
            services.AddSingleton<IFurionCacheAnchor>(new SlowCacheAnchor());
            for (var index = 0; index < 119; index++)
            {
                services.AddSingleton<IFurionCacheAnchor>(new NoopCacheAnchor());
            }
        });
        using var directory = PreparePluginDirectory();
        var record = CreateRecord(directory.Path);
        await graph.Host.ActivateAsync(record, cancellationToken);
        var loadContextReference = CreateLoadContextReference(graph.Host);

        await graph.Host.DeactivateAsync(record, cancellationToken: cancellationToken);

        await Assert.That(loadContextReference.IsAlive).IsTrue()
            .Because("An anchor that outlived the eviction budget still holds the load context, so unloading it would be futile.");
        var ledger = graph.Root.GetRequiredService<FurionPendingLedger>();
        await Assert.That(ledger.GetRestarts().Any(restart => string.Equals(restart.PluginId, record.PluginId, StringComparison.Ordinal))).IsTrue()
            .Because("Incomplete cache eviction must register the plugin as restart-pending instead of pretending the load context was unloaded.");
    }

    /// <summary>
    /// 验证等待生命周期门超时时抛带看门狗错误码的领域异常
    /// </summary>
    /// <remarks>
    /// 管理面只能拿到登记在册的错误码，不能泄漏基础类库超时异常。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_LifecycleGateWaitTimesOut_ThrowsWatchdogTimeout(CancellationToken cancellationToken)
    {
        using var graph = await HostGraph.Build();
        using var directory = PreparePluginDirectory();
        var record = CreateRecord(directory.Path);
        await graph.Host.ActivateAsync(record, cancellationToken);
        graph.Host.LifecycleGateWaitTimeout = TimeSpan.FromMilliseconds(50);
        var handle = graph.Tracker.Register(record.PluginId, new DefaultHttpContext());
        var pauseEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var pauseRelease = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        graph.Host.SetChangeGatePause(_ =>
        {
            pauseEntered.TrySetResult();
            return new ValueTask<IAsyncDisposable>(WaitForPauseReleaseAsync(pauseRelease.Task));
        });

        var firstDeactivation = graph.Host.DeactivateAsync(record, cancellationToken: cancellationToken);
        try
        {
            await pauseEntered.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

            var exception = (await Assert.That(() => graph.Host.DeactivateAsync(record, cancellationToken: cancellationToken))
                .ThrowsExactly<FurionPluginOperationException>())!;

            await Assert.That(exception.Code).IsEqualTo(FurionDefaults.WatchdogTimeoutCode);
            await Assert.That(exception.Message).Contains("shutdown").WithComparison(StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            graph.Tracker.Release(record.PluginId, handle);
            pauseRelease.TrySetResult();
            await firstDeactivation;
        }
    }

    /// <summary>
    /// 验证卸载后生命周期门闩被移除且再次激活重新创建
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_RemovesIdleLifecycleGateAndRecreatesOnNextActivation(CancellationToken cancellationToken)
    {
        using var graph = await HostGraph.Build();
        using var directory = PreparePluginDirectory();
        var record = CreateRecord(directory.Path);

        await graph.Host.ActivateAsync(record, cancellationToken);
        await Assert.That(graph.Host.LifecycleGateCount).IsEqualTo(1);

        await graph.Host.DeactivateAsync(record, cancellationToken: cancellationToken);
        await Assert.That(graph.Host.LifecycleGateCount).IsEqualTo(0)
            .Because("A deactivated plugin without a runtime entry must not keep its lifecycle gate; otherwise ten thousand install and uninstall cycles leak ten thousand semaphores.");

        await graph.Host.ActivateAsync(record, cancellationToken);
        await Assert.That(graph.Host.LifecycleGateCount).IsEqualTo(1)
            .Because("A new activation after cleanup must recreate the lifecycle gate.");

        await graph.Host.DeactivateAsync(record, cancellationToken: cancellationToken);
        await Assert.That(graph.Host.LifecycleGateCount).IsEqualTo(0);
    }

    /// <summary>
    /// 构造插件记录
    /// </summary>
    /// <param name="installPath">安装目录</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord CreateRecord(string installPath) => new()
    {
        PluginId = "test-plugin",
        Manifest = TestHelpers.Manifest("test-plugin"),
        State = FurionPluginState.Enabled,
        InstallPath = installPath,
        InstalledAt = DateTimeOffset.UtcNow,
        Entry = "Furion.TestPlugin.dll"
    };

    /// <summary>
    /// 准备插件安装目录
    /// </summary>
    /// <remarks>
    /// 复制测试插件程序集与本地依赖到临时目录。
    /// </remarks>
    /// <returns>临时目录句柄</returns>
    private static TempPluginDirectory PreparePluginDirectory()
    {
        var directory = TestHelpers.CreateTempDirectory();
        var output = AppContext.BaseDirectory;
        foreach (var file in new[] { "Furion.TestPlugin.dll", "Furion.TestPlugin.deps.json", "Furion.TestPlugin.Dependency.dll" })
        {
            File.Copy(Path.Combine(output, file), Path.Combine(directory, file));
        }

        return new TempPluginDirectory(directory);
    }

    /// <summary>
    /// 创建已激活插件的装载上下文弱引用
    /// </summary>
    /// <remarks>
    /// 禁止内联，方法返回后不保留装载上下文强引用。
    /// </remarks>
    /// <param name="host">运行时宿主</param>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CreateLoadContextReference(FurionPluginRuntimeHost host)
    {
        var assembly = host.GetAssembly("test-plugin")!;
        return new WeakReference(AssemblyLoadContext.GetLoadContext(assembly)!);
    }

    /// <summary>
    /// 等待暂停放行并返回空作用域
    /// </summary>
    /// <param name="release">放行信号</param>
    /// <returns>空异步作用域</returns>
    private static async Task<IAsyncDisposable> WaitForPauseReleaseAsync(Task release)
    {
        await release;
        return new NoopAsyncDisposable();
    }

    /// <summary>
    /// 不执行任何清理的异步作用域
    /// </summary>
    private sealed class NoopAsyncDisposable : IAsyncDisposable
    {
        /// <inheritdoc />
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>
    /// 永不完成清理的缓存锚点
    /// </summary>
    /// <remarks>
    /// 在锚点预算内挂住，用来触发未清完标记。
    /// </remarks>
    private sealed class SlowCacheAnchor : IFurionCacheAnchor
    {
        /// <inheritdoc />
        public void Evict(FurionCacheEvictionContext context)
        {
            using var hang = new ManualResetEventSlim(false);
            hang.Wait(TimeSpan.FromSeconds(1));
        }
    }

    /// <summary>
    /// 立即完成的缓存锚点
    /// </summary>
    /// <remarks>
    /// 把锚点总数抬到让每个锚点的预算小于 1 秒。
    /// </remarks>
    private sealed class NoopCacheAnchor : IFurionCacheAnchor
    {
        /// <inheritdoc />
        public void Evict(FurionCacheEvictionContext context)
        {
        }
    }

    /// <summary>
    /// 测试插件临时目录的释放句柄
    /// </summary>
    /// <remarks>
    /// 释放时递归删除整个目录。
    /// 删除被占用或无权限时静默跳过。
    /// </remarks>
    /// <param name="Path">目录路径</param>
    private sealed record TempPluginDirectory(string Path) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
