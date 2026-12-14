// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

extern alias FurionPack;
using Furion.Plugins.Dependency;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using FurionPack::Furion.Pack;
using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 测试共用的工具方法与假实现集合
/// </summary>
internal static class TestHelpers
{
    /// <summary>
    /// 读取身份插件首次启动生成的初始管理员口令
    /// </summary>
    /// <param name="contentRoot">宿主内容根</param>
    /// <returns>初始口令</returns>
    internal static string ReadInitialAdminPassword(string contentRoot)
    {
        var path = Path.Combine(contentRoot, "furion-data", "furion-identity", "initial-admin.json");
        var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty("password").GetString()!;
    }

    /// <summary>
    /// 为待重启升级副本写入预期哈希表
    /// </summary>
    /// <remarks>
    /// 应用副本前按该表复验内容，测试直接搭建暂存副本时同样要写。
    /// </remarks>
    /// <param name="options">大脑配置</param>
    /// <param name="contentRoot">宿主内容根</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="stagedPath">待重启升级目录</param>
    internal static void WriteStagedUpgradeIntegrity(FurionOptions options, string contentRoot, string pluginId, string stagedPath)
    {
        var environment = new FakeEnvironment(contentRoot);
        FurionPackageIntegrity.WriteFromDirectoryAsync(stagedPath, pluginId, options, environment, CancellationToken.None).GetAwaiter().GetResult(); // furion-wait-discipline-ignore: 同步测试夹具需在非异步 API 内写完整性表，调用只做本地文件哈希 | 为何有界: 只哈希本地暂存目录，无外部等待
        var tablePath = FurionPackageIntegrity.GetFilePath(options, environment, pluginId);
        File.WriteAllBytes(FurionPackageIntegrity.GetStagedFilePath(options, environment, pluginId), File.ReadAllBytes(tablePath));
        File.Delete(tablePath);
    }

    /// <summary>
    /// 创建指定计数器的指标监听者
    /// </summary>
    /// <param name="instrumentName">计数器指标名</param>
    /// <param name="values">收集每次记录的数值</param>
    /// <param name="tagValues">收集指定标签的取值，为空表示不收集标签</param>
    /// <param name="tagKey">要收集的标签名，默认 <c>reason</c></param>
    /// <returns>指标监听者，用完释放</returns>
    /// <exception cref="ArgumentNullException">指标名或收集清单为 null 时抛出</exception>
    /// <exception cref="ArgumentException">指标名为空或只含空白时抛出</exception>
    internal static MeterListener AttachCounterListener(string instrumentName, List<int> values, List<string>? tagValues = null, string tagKey = "reason")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instrumentName);
        ArgumentNullException.ThrowIfNull(values);
        var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Meter.Name == FurionMetrics.MeterName && instrument.Name == instrumentName)
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };

        listener.SetMeasurementEventCallback<int>((instrument, value, tags, _) =>
        {
            if (instrument.Name != instrumentName)
            {
                return;
            }

            values.Add(value);
            if (tagValues is null)
            {
                return;
            }

            var matched = string.Empty;
            foreach (var tag in tags)
            {
                if (tag.Key == tagKey)
                {
                    matched = tag.Value?.ToString() ?? string.Empty;
                }
            }

            tagValues.Add(matched);
        });

        listener.Start();
        RuntimeHelpers.RunClassConstructor(typeof(FurionMetrics).TypeHandle);
        return listener;
    }

    /// <summary>
    /// 限时等到目标被回收
    /// </summary>
    /// <remarks>
    /// 退避重试至多 5 秒，到点即返回。
    /// </remarks>
    /// <param name="contextReference">目标弱引用，可为普通对象或装载上下文</param>
    /// <exception cref="ArgumentNullException">目标弱引用为空时抛出</exception>
    internal static void WaitForCollection(WeakReference contextReference)
    {
        ArgumentNullException.ThrowIfNull(contextReference);
        ForceFullCollection();
        if (!contextReference.IsAlive)
        {
            return;
        }

        var deadline = Environment.TickCount64 + (long)TimeSpan.FromSeconds(5).TotalMilliseconds;
        var delayMs = 10;
        while (contextReference.IsAlive && Environment.TickCount64 < deadline)
        {
            Thread.Sleep(delayMs); // furion-wait-discipline-ignore: bounded backoff inside a 5s deadline loop | 为何有界: 等待有显式上限与取消令牌，超时即失败
            ForceFullCollection();
            delayMs = Math.Min(delayMs * 2, 200);
        }
    }

    /// <summary>
    /// 强制完整阻塞回收并压缩大对象堆
    /// </summary>
    /// <remarks>
    /// 阻塞当前线程，等回收与终结器处理完。
    /// </remarks>
    internal static void ForceFullCollection()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
    }

    /// <summary>
    /// 限时等到可回收的装载上下文卸载
    /// </summary>
    /// <remarks>
    /// 超时打印诊断后抛出异常，调用方不得把超时当作已回收。
    /// </remarks>
    /// <param name="reference">指向装载上下文或其对象的弱引用</param>
    /// <param name="timeout">总等待上限，默认 30 秒</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">目标弱引用为空时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    /// <exception cref="InvalidOperationException">超时仍未回收时抛出</exception>
    internal static async Task WaitForUnloadAsync(WeakReference reference, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reference);
        var hook = HookUnloading(reference);
        try
        {
            var deadline = Environment.TickCount64 + (long)(timeout ?? TimeSpan.FromSeconds(30)).TotalMilliseconds;

            ForceFullCollection();
            while (reference.IsAlive && Environment.TickCount64 < deadline)
            {
                if (hook is not null && !hook.Unloaded.IsCompletedSuccessfully)
                {
                    var remaining = deadline - Environment.TickCount64;
                    var boundedWait = TimeSpan.FromMilliseconds(Math.Clamp(remaining, 1, 50));
                    await Task.WhenAny(hook.Unloaded, Task.Delay(boundedWait, cancellationToken)).ConfigureAwait(false);
                }
                await Task.Run(static () => { }, cancellationToken).ConfigureAwait(false);
                ForceFullCollection();

                if (hook is not null && hook.Unloaded.IsCompletedSuccessfully)
                {
                    await Task.Run(static () => { }, cancellationToken).ConfigureAwait(false);
                    ForceFullCollection();
                }
            }

            if (reference.IsAlive)
            {
                TestContext.Current!.Output.WriteLine(hook?.Unloaded.IsCompletedSuccessfully is true
                    ? "WaitForUnload: unloading fired but the context object was not collected before the timeout (GC scheduling)."
                    : "WaitForUnload: unloading did not fire before the timeout; a strong root may still reference the plugin.");
                TestContext.Current!.Output.WriteLine("WaitForUnload static probe: " + DescribeStaticReferences(reference));
                throw new InvalidOperationException(hook?.Unloaded.IsCompletedSuccessfully is true
                    ? "WaitForUnload: unloading fired but the context object was not collected before the timeout."
                    : "WaitForUnload: unloading did not fire before the timeout; a strong root may still reference the plugin.");
            }
        }
        finally
        {
            hook?.Unhook();
        }
    }

    /// <summary>
    /// 挂接装载上下文卸载事件
    /// </summary>
    /// <param name="reference">目标弱引用</param>
    /// <returns>卸载事件挂接，无法解析装载上下文时为空</returns>
    private static UnloadingHook? HookUnloading(WeakReference reference)
    {
        var context = ResolveLoadContext(reference);
        return context is null ? null : new UnloadingHook(context);
    }

    /// <summary>
    /// 从弱引用解析装载上下文
    /// </summary>
    /// <remarks>
    /// 弱引用指向装载上下文或其入口程序集时返回对应上下文。
    /// </remarks>
    /// <param name="reference">目标弱引用</param>
    /// <returns>能解析到的装载上下文，否则为空</returns>
    private static AssemblyLoadContext? ResolveLoadContext(WeakReference reference)
    {
        if (reference.Target is AssemblyLoadContext loadContext)
        {
            return loadContext;
        }

        if (reference.Target is Assembly assembly)
        {
            return AssemblyLoadContext.GetLoadContext(assembly);
        }

        return null;
    }

    /// <summary>
    /// 监听可回收装载上下文卸载事件的挂接件
    /// </summary>
    private sealed class UnloadingHook
    {
        /// <summary>
        /// 卸载完成信号
        /// </summary>
        private readonly TaskCompletionSource _unloaded = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// 装载上下文弱引用
        /// </summary>
        private readonly WeakReference<AssemblyLoadContext> _context;

        /// <summary>
        /// 卸载事件处理委托
        /// </summary>
        private readonly Action<AssemblyLoadContext> _handler;

        /// <summary>
        /// 挂接指定装载上下文的卸载事件
        /// </summary>
        /// <param name="context">装载上下文</param>
        public UnloadingHook(AssemblyLoadContext context)
        {
            _context = new WeakReference<AssemblyLoadContext>(context);
            _handler = _ => _unloaded.TrySetResult();
            context.Unloading += _handler;
        }

        /// <summary>
        /// 卸载完成的任务
        /// </summary>
        public Task Unloaded => _unloaded.Task;

        /// <summary>
        /// 卸载事件退订
        /// </summary>
        /// <remarks>
        /// 上下文已回收时弱引用取不到目标，无需退订。
        /// </remarks>
        public void Unhook()
        {
            if (_context.TryGetTarget(out var context))
            {
                context.Unloading -= _handler;
            }
        }
    }

    /// <summary>
    /// 列出静态字段中仍引用目标装载上下文的条目
    /// </summary>
    /// <remarks>
    /// 只在卸载超时后调用，反射失败时跳过。
    /// 只扫描非可回收装载上下文的程序集。
    /// </remarks>
    /// <param name="reference">装载上下文弱引用</param>
    /// <returns>按声明类型与字段名排序的引用描述</returns>
    private static string DescribeStaticReferences(WeakReference reference)
    {
        if (!reference.IsAlive)
        {
            return "none";
        }

        var target = reference.Target;
        var findings = new List<string>();
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.IsDynamic)
            {
                continue;
            }

            if (AssemblyLoadContext.GetLoadContext(assembly)?.IsCollectible is true)
            {
                continue;
            }

            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.Where(static type => type is not null).Cast<Type>().ToArray();
            }
            catch (Exception)
            {
                continue;
            }

            foreach (var type in types)
            {
                FieldInfo[] fields;
                try
                {
                    fields = type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                }
                catch (Exception)
                {
                    continue;
                }

                foreach (var field in fields)
                {
                    object? value;
                    try
                    {
                        value = field.GetValue(null);
                    }
                    catch (Exception)
                    {
                        continue;
                    }

                    if (ReferencesTarget(value, target))
                    {
                        findings.Add(type.FullName + "." + field.Name);
                    }
                }
            }
        }

        return findings.Count == 0 ? "none" : string.Join(", ", findings.OrderBy(static item => item, StringComparer.Ordinal));
    }

    /// <summary>
    /// 判断值是否直接或经装载上下文引用目标
    /// </summary>
    /// <param name="value">待检查值</param>
    /// <param name="target">目标对象</param>
    /// <returns>引用目标时返回真</returns>
    private static bool ReferencesTarget(object? value, object? target)
    {
        if (value is null || target is null)
        {
            return false;
        }

        if (ReferenceEquals(value, target))
        {
            return true;
        }

        if (value is Assembly assembly)
        {
            try
            {
                return ReferenceEquals(AssemblyLoadContext.GetLoadContext(assembly), target);
            }
            catch (Exception)
            {
                return false;
            }
        }

        if (value is Type type)
        {
            try
            {
                return ReferenceEquals(AssemblyLoadContext.GetLoadContext(type.Assembly), target);
            }
            catch (Exception)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// 内容根到存活测试宿主的映射
    /// </summary>
    /// <remarks>
    /// 删除临时内容根前必须先释放登记的宿主。
    /// 否则配置重载的文件监听会在目录消失后报错。
    /// </remarks>
    internal static readonly ConcurrentDictionary<string, FurionTestApp> s_rootHosts = new(StringComparer.Ordinal);

    /// <summary>
    /// 内容根到存活 Web 宿主的映射
    /// </summary>
    /// <remarks>
    /// 直接经 <c>CreateBuilder</c> 建立的宿主不在测试夹具里。
    /// 删除临时根前同样要先释放。
    /// </remarks>
    internal static readonly ConcurrentDictionary<string, WebApplication> s_rootApps = new(StringComparer.Ordinal);

    /// <summary>
    /// 限时重试删除目录
    /// </summary>
    /// <remarks>
    /// 先释放登记宿主再删除目录，删不掉时放弃。
    /// 目录删除本身不抛异常。
    /// </remarks>
    /// <param name="directory">目录路径</param>
    /// <param name="wait">是否同步等待删除完成，默认假</param>
    /// <exception cref="TimeoutException">释放登记宿主或应用超时未结束时抛出</exception>
    internal static void TryDeleteDirectory(string directory, bool wait = false)
    {
        if (s_rootHosts.TryRemove(directory, out var liveHost))
        {
            liveHost.Dispose();
        }

        if (s_rootApps.TryRemove(directory, out var liveApp))
        {
            try
            {
                liveApp.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
            }
            catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
            {
            }
        }

        if (!Directory.Exists(directory))
        {
            return;
        }

        if (wait)
        {
            for (var attempt = 0; attempt < 50 && Directory.Exists(directory); attempt++)
            {
                try
                {
                    Directory.Delete(directory, recursive: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    ForceFullCollection();
                    Thread.Sleep(100); // furion-wait-discipline-ignore: bounded directory delete wait | 为何有界: 最多 50 次、每次 100 毫秒
                }
            }

            return;
        }

        if (!OperatingSystem.IsWindows())
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }

            return;
        }

        var deletion = Task.Run(() =>
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        });
        _ = deletion.Wait(TimeSpan.FromSeconds(2));
    }

    /// <summary>
    /// 创建已装配大脑但未联网启动的真实宿主应用
    /// </summary>
    /// <remarks>
    /// 服务按真实产品装配，不启动网络监听。
    /// 插件由注册中心在进程内安装。
    /// </remarks>
    /// <param name="contentRoot">内容根目录，空时新建临时目录并在释放时删除</param>
    /// <param name="configure">大脑配置回调，空时不额外配置</param>
    /// <param name="environmentName">宿主环境名，空时取进程环境</param>
    /// <param name="configureServices">服务注册回调，空时不额外注册</param>
    /// <returns>可释放的测试宿主</returns>
    internal static FurionTestApp CreateApp(string? contentRoot = null, Action<FurionOptions>? configure = null, string? environmentName = null, Action<IServiceCollection>? configureServices = null)
    {
        var root = contentRoot ?? CreateTempDirectory();
        var ownsRoot = contentRoot is null;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root, EnvironmentName = environmentName });
        builder.AddFurion(options =>
        {
            options.Modules.LogOrder = false;
            options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn;
            configure?.Invoke(options);
        });
        builder.Logging.ClearProviders();
        configureServices?.Invoke(builder.Services);
        var app = builder.Build();
        app.UseFurion();
        var instance = new FurionTestApp(app, root, ownsRoot);
        s_rootHosts[root] = instance;
        return instance;
    }

    /// <summary>
    /// 构造测试用发现来源
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="sourceName">来源名，与插件标识拼成唯一来源标识</param>
    /// <param name="assembly">来源程序集</param>
    /// <param name="fingerprint">内容指纹</param>
    /// <returns>发现来源</returns>
    internal static FurionDiscoverySource DiscoverySource(string pluginId, string sourceName, Assembly assembly, string fingerprint)
        => new($"{pluginId}/{sourceName}", pluginId, assembly, fingerprint);

    /// <summary>
    /// 计算宿主指纹
    /// </summary>
    /// <returns>宿主指纹</returns>
    internal static string HostFingerprint() => new FurionLicenseVerifier().ComputeHostFingerprint();

    /// <summary>
    /// 创建宿主域租户上下文
    /// </summary>
    /// <returns>租户上下文</returns>
    internal static FurionTenant Tenant() => new();

    /// <summary>
    /// 构建插件清单
    /// </summary>
    /// <param name="id">插件标识</param>
    /// <param name="dependencies">依赖声明，默认空</param>
    /// <param name="version">版本，默认 1.0.0</param>
    /// <param name="entry">入口程序集名，空表示按插件标识推导</param>
    /// <param name="system">是否系统级插件，默认假</param>
    /// <param name="home">根地址落点，默认空</param>
    /// <returns>插件清单</returns>
    internal static FurionPluginManifest Manifest(string id, string[]? dependencies = null, string version = "1.0.0", string? entry = null, bool system = false, string? home = null) => new()
    {
        Id = id,
        Name = id + "-name",
        Version = version,
        Dependencies = [.. (dependencies ?? []).Select(FurionPluginDependency.Parse)],
        Entry = string.IsNullOrWhiteSpace(entry) ? id + ".dll" : entry,
        IsSystem = system,
        Home = home
    };

    /// <summary>
    /// 在目录内写入插件清单并按需补入口占位文件
    /// </summary>
    /// <param name="directory">插件目录</param>
    /// <param name="manifest">插件清单</param>
    internal static void WriteManifest(string directory, FurionPluginManifest manifest)
    {
        File.WriteAllText(Path.Combine(directory, FurionDefaults.ManifestFileName), JsonSerializer.Serialize(manifest));
        if (!string.IsNullOrWhiteSpace(manifest.Entry))
        {
            File.WriteAllText(Path.Combine(directory, manifest.Entry), "stub");
        }
    }

    /// <summary>
    /// 构建含清单的插件 zip 包
    /// </summary>
    /// <param name="manifest">插件清单</param>
    /// <returns>包流</returns>
    internal static MemoryStream PackageWithManifest(FurionPluginManifest manifest)
    {
        var json = JsonSerializer.Serialize(manifest);
        var entries = new List<(string Path, string Content)> { ("furion-plugin.json", json) };
        if (!string.IsNullOrWhiteSpace(manifest.Entry))
        {
            entries.Add((manifest.Entry, "stub"));
        }

        return Package([.. entries]);
    }

    /// <summary>
    /// 构建插件 zip 包
    /// </summary>
    /// <param name="entries">包条目，路径与文本内容</param>
    /// <returns>包流</returns>
    internal static MemoryStream Package(params (string Path, string Content)[] entries)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in entries)
            {
                var entry = zip.CreateEntry(path);
                using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>
    /// 计算包内容签名摘要
    /// </summary>
    /// <remarks>
    /// 清单文件不参与摘要，条目按路径排序保证结果稳定。
    /// </remarks>
    /// <param name="entries">包内容条目，路径与文本内容</param>
    /// <returns>包内容摘要十六进制字符串</returns>
    internal static string PackageDigest(params (string Path, string Content)[] entries)
    {
        var lines = entries
            .OrderBy(static entry => entry.Path, StringComparer.Ordinal)
            .Select(static entry => entry.Path.Replace('\\', '/') + ":" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(entry.Content))));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines))));
    }

    /// <summary>
    /// 计算包内容签名摘要
    /// </summary>
    /// <remarks>
    /// 清单文件不参与摘要，条目按路径排序保证结果稳定。
    /// </remarks>
    /// <param name="entries">包内容条目，路径与文本内容</param>
    /// <returns>包内容摘要十六进制字符串</returns>
    internal static async Task<string> PackageDigestAsync(params (string Path, string Content)[] entries)
    {
        var files = entries.Select(static entry =>
            new KeyValuePair<string, Func<CancellationToken, Task<Stream>>>(entry.Path,
                _ => Task.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(entry.Content))))).ToArray();
        return await FurionPackageEntryDigest.ComputePackageAsync(files).ConfigureAwait(false);
    }

    /// <summary>
    /// 超时重试执行
    /// </summary>
    /// <remarks>
    /// 只重试 <see cref="TimeoutException" />，不掩盖其他失败。
    /// </remarks>
    /// <typeparam name="T">结果类型</typeparam>
    /// <param name="action">重试动作</param>
    /// <param name="attempts">重试次数，默认 3</param>
    /// <returns>动作结果</returns>
    /// <exception cref="TimeoutException">重试用尽时抛出最后一次超时</exception>
    internal static async Task<T> RetryOnTimeoutAsync<T>(Func<Task<T>> action, int attempts = 3)
    {
        TimeoutException? last = null;
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            try
            {
                return await action();
            }
            catch (TimeoutException exception)
            {
                last = exception;
            }
        }

        throw last!;
    }

    /// <summary>
    /// 判断测试程序集是否为 Debug 构建
    /// </summary>
    /// <remarks>
    /// JIT 优化被禁用即视为 Debug 构建。
    /// </remarks>
    /// <returns>Debug 构建返回真</returns>
    internal static bool IsDebugBuild()
    {
        var debuggable = typeof(TestHelpers).Assembly.GetCustomAttribute<DebuggableAttribute>();
        return debuggable is not null && debuggable.IsJITOptimizerDisabled;
    }

    /// <summary>
    /// 按构建配置缩放规模
    /// </summary>
    /// <remarks>
    /// 行为断言在两种配置下都执行。
    /// </remarks>
    /// <param name="full">Release 下的规模</param>
    /// <param name="reduced">Debug 下的规模</param>
    /// <returns>当前构建配置下应使用的规模</returns>
    internal static int ScaleSize(int full, int reduced) => IsDebugBuild() ? reduced : full;

    /// <summary>
    /// 断言耗时在预算内
    /// </summary>
    /// <remarks>
    /// Debug 构建只打印不断言，任何配置都打印实际耗时。
    /// </remarks>
    /// <param name="actual">实际耗时</param>
    /// <param name="budget">时间预算</param>
    /// <param name="label">用例标签，诊断输出与失败消息使用</param>
    internal static void AssertWithinTimingBudget(TimeSpan actual, TimeSpan budget, string label)
    {
        TestContext.Current!.Output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"DIAG timing {label}: actual={actual.TotalSeconds:n1}s budget={budget.TotalSeconds:n1}s optimized={!IsDebugBuild()}"));
        if (IsDebugBuild())
        {
            return;
        }

        Fail.Unless(actual < budget, $"{label} took {actual}, exceeding the {budget} budget.");
    }

    /// <summary>
    /// 创建临时目录
    /// </summary>
    /// <returns>临时目录绝对路径</returns>
    internal static string CreateTempDirectory()
    {
        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "furion-tests-" + Guid.NewGuid().ToString("N"))).FullName;
        RegisterTempDirectory(directory);
        return directory;
    }

    /// <summary>
    /// 本进程创建的临时目录登记表
    /// </summary>
    private static readonly ConcurrentDictionary<string, byte> s_tempDirectories = new(StringComparer.Ordinal);

    /// <summary>
    /// 进程退出兜底清理尚未删除的临时目录
    /// </summary>
    /// <param name="directory">临时目录绝对路径</param>
    private static void RegisterTempDirectory(string directory)
    {
        if (s_tempDirectories.IsEmpty)
        {
            AppDomain.CurrentDomain.ProcessExit += (_, _) => CleanupTempDirectories();
        }

        _ = s_tempDirectories.TryAdd(directory, 0);
    }

    /// <summary>
    /// 清理本进程创建的临时目录
    /// </summary>
    private static void CleanupTempDirectories()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var remaining = new List<string>();
        foreach (var directory in s_tempDirectories.Keys)
        {
            TryDeleteDirectory(directory);
            if (Directory.Exists(directory))
            {
                remaining.Add(directory);
            }
        }

        SpawnDeferredCleanup(remaining);
    }

    /// <summary>
    /// 把仍被锁住的临时目录交给独立进程删除
    /// </summary>
    /// <remarks>
    /// 进程退出时装载上下文里的文件映射还没关闭，本进程删不掉。
    /// 交给独立进程在父进程退出后删除，只删本进程登记过的目录。
    /// </remarks>
    /// <param name="directories">本进程登记且退出时仍存在的临时目录</param>
    private static void SpawnDeferredCleanup(IReadOnlyList<string> directories)
    {
        if (directories.Count == 0)
        {
            return;
        }

        var command = new StringBuilder("Start-Sleep -Seconds 3;");
        foreach (var directory in directories)
        {
            _ = command.Append(" Remove-Item -LiteralPath '").Append(directory.Replace("'", "''", StringComparison.Ordinal)).Append("' -Recurse -Force -ErrorAction SilentlyContinue;");
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "pwsh",
                Arguments = "-NoProfile -NonInteractive -Command \"" + command.ToString().Replace("\"", "\\\"", StringComparison.Ordinal) + "\"",
                CreateNoWindow = true,
                UseShellExecute = false
            });
        }
        catch (Exception)
        {
        }
    }

    /// <summary>
    /// 用真实打包器打包测试暂存目录
    /// </summary>
    /// <remarks>
    /// 暂存目录由构建期复制产生，运行期只读。
    /// 打包和临时包删除都按有限重试处理文件被独占的情况。
    /// 重试耗尽仍抛出原异常，临时包删不掉时放弃删除。
    /// </remarks>
    /// <param name="stagingFolder">暂存目录名</param>
    /// <param name="includeXmlDocs">是否随包携带 XML 文档，默认假</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>插件包内存流</returns>
    /// <exception cref="ArgumentNullException">暂存目录名为 null 时抛出</exception>
    /// <exception cref="ArgumentException">暂存目录名为空或只含空白时抛出</exception>
    /// <exception cref="IOException">文件被占用且重试用尽时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">文件无权限且重试用尽时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    internal static async Task<MemoryStream> PackStagingAsync(string stagingFolder, bool includeXmlDocs = false, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stagingFolder);
        var source = Path.Combine(AppContext.BaseDirectory, "_plugin-staging", stagingFolder);
        var outputPath = Path.Combine(Path.GetTempPath(), "furion-" + Guid.NewGuid().ToString("N") + ".fpkg");
        try
        {
            const int maxAttempts = 8;
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await new FurionPacker().PackAsync(new FurionPackOptions
                    {
                        SourceDirectory = source,
                        OutputPath = outputPath,
                        IncludeXmlDocs = includeXmlDocs
                    }, cancellationToken);
                    break;
                }
                catch (Exception ex) when ((ex is IOException or UnauthorizedAccessException) && attempt < maxAttempts)
                {
                    TestContext.Current!.Output.WriteLine($"DIAG pack-staging retry source={stagingFolder} attempt={attempt} error={ex.GetType().Name}");
                    await Task.Delay(TimeSpan.FromMilliseconds(200 * attempt), cancellationToken);
                }
            }

            return new MemoryStream(await File.ReadAllBytesAsync(outputPath, cancellationToken));
        }
        finally
        {
            TryDeleteTempPackage(outputPath);
        }
    }

    /// <summary>
    /// 尽力删除打包产出的临时包文件
    /// </summary>
    /// <remarks>
    /// 外部进程可能瞬时独占新写入的临时文件，短退避有限重试后放弃删除，不抛出。
    /// </remarks>
    /// <param name="outputPath">临时包文件路径</param>
    private static void TryDeleteTempPackage(string outputPath)
    {
        for (var attempt = 0; attempt < 4; attempt++)
        {
            try
            {
                if (File.Exists(outputPath))
                {
                    File.Delete(outputPath);
                }

                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 3)
                {
                    return;
                }

                Thread.Sleep(50 * (attempt + 1)); // furion-wait-discipline-ignore: bounded package write retry, 4 attempts | 为何有界: 最多 4 次、线性退避 50/100/150 毫秒，失败只返回
            }
        }
    }

    /// <summary>
    /// 获取本机空闲端口
    /// </summary>
    /// <returns>空闲端口号</returns>
    internal static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>
    /// 把普通流包装成不可寻址的只读流
    /// </summary>
    /// <remarks>
    /// 寻址指随意移动读写位置，包装后 <see cref="Stream.CanSeek" /> 恒为假。
    /// 只转发读操作，写、定位、取长度、刷新全部抛 <see cref="NotSupportedException" />。
    /// </remarks>
    internal sealed class NonSeekableStream : Stream
    {
        /// <summary>
        /// 内部流
        /// </summary>
        private readonly Stream _inner;

        /// <summary>
        /// 初始化不可寻址流
        /// </summary>
        /// <param name="inner">内部流</param>
        public NonSeekableStream(Stream inner) => _inner = inner;

        /// <inheritdoc />
        public override bool CanRead => _inner.CanRead;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <inheritdoc />
        public override void Flush() => throw new NotSupportedException();

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>
    /// 测试用宿主环境假实现
    /// </summary>
    /// <remarks>
    /// 内容根由调用方传入。
    /// 环境名默认 <c>Development</c>，文件提供器用空实现。
    /// </remarks>
    internal sealed class FakeEnvironment : IHostEnvironment
    {
        /// <summary>
        /// 初始化假宿主环境
        /// </summary>
        /// <param name="contentRootPath">内容根目录</param>
        public FakeEnvironment(string contentRootPath) => ContentRootPath = contentRootPath;

        /// <inheritdoc />
        public string ApplicationName { get; set; } = "Furion.Tests";

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

        /// <inheritdoc />
        public string ContentRootPath { get; set; }

        /// <inheritdoc />
        public string EnvironmentName { get; set; } = "Development";
    }

    /// <summary>
    /// 插件运行宿主的内存假实现
    /// </summary>
    /// <remarks>
    /// 只把激活与停用的插件标识记进清单，不真装载程序集。
    /// 给激活异常或停用异常属性赋值可模拟失败。
    /// 程序集与插件实例经注入的委托返回。
    /// </remarks>
    internal sealed class FakePluginHost : IFurionPluginHost
    {
        /// <summary>
        /// 激活异常
        /// </summary>
        /// <remarks>
        /// 非空时激活抛出对应异常。
        /// </remarks>
        public Exception? ActivateError { get; set; }

        /// <summary>
        /// 停用异常
        /// </summary>
        /// <remarks>
        /// 非空时停用抛出对应异常。
        /// </remarks>
        public Exception? DeactivateError { get; set; }

        /// <summary>
        /// 已激活的插件标识清单
        /// </summary>
        public List<string> Activated { get; } = [];

        /// <summary>
        /// 已停用的插件标识清单
        /// </summary>
        public List<string> Deactivated { get; } = [];

        /// <summary>
        /// 停用前回调
        /// </summary>
        /// <remarks>
        /// 在记录停用之前调用，在退役时点观察安装目录等现场。
        /// </remarks>
        public Action<FurionPluginRecord>? DeactivateHook { get; set; }

        /// <inheritdoc />
        public Task ActivateAsync(FurionPluginRecord record, CancellationToken cancellationToken)
        {
            if (ActivateError is not null)
            {
                throw ActivateError;
            }

            Activated.Add(record.PluginId);
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task ActivateDeveloperAsync(FurionPluginRecord record, CancellationToken cancellationToken)
        {
            if (ActivateError is not null)
            {
                throw ActivateError;
            }

            Activated.Add(record.PluginId);
            return Task.CompletedTask;
        }

        /// <summary>
        /// 程序集解析器
        /// </summary>
        /// <remarks>
        /// 测试注入程序集映射。
        /// </remarks>
        public Func<string, Assembly?> AssemblyResolver { get; set; } = _ => null;

        /// <inheritdoc />
        public Assembly? GetAssembly(string pluginId) => AssemblyResolver(pluginId);

        /// <inheritdoc />
        public IReadOnlyList<FurionActivePluginSnapshot> GetAssemblies() => [];

        /// <summary>
        /// 插件实例解析器
        /// </summary>
        /// <remarks>
        /// 测试注入插件实例映射，可为任意对象。
        /// </remarks>
        public Func<string, object?> PluginResolver { get; set; } = _ => null;

        /// <inheritdoc />
        public object? GetPlugin(string pluginId) => PluginResolver(pluginId);

        /// <summary>
        /// 激活看门狗隔离的插件标识
        /// </summary>
        public HashSet<string> Quarantined { get; } = new(StringComparer.Ordinal);

        /// <inheritdoc />
        public bool IsQuarantined(string pluginId) => Quarantined.Contains(pluginId);

        /// <inheritdoc />
        public FurionPluginActivationFailure? ConsumeActivationAttempt(string pluginId) => null;

        /// <inheritdoc />
        public Task DeactivateAsync(FurionPluginRecord record, FurionDiscoveryRetireReason reason = FurionDiscoveryRetireReason.Disabled, CancellationToken cancellationToken = default)
        {
            if (DeactivateError is not null)
            {
                throw DeactivateError;
            }

            DeactivateHook?.Invoke(record);
            Deactivated.Add(record.PluginId);
            return Task.CompletedTask;
        }
    }

    /// <summary>
    /// 宿主生命周期的内存假实现
    /// </summary>
    /// <remarks>
    /// 重启与停止都只累计调用次数，不真正重启或停止进程。
    /// 返回值由结果属性预设，默认成功。
    /// </remarks>
    internal sealed class FakeHostLifecycle : IFurionHostLifecycle
    {
        /// <summary>
        /// 预设结果
        /// </summary>
        public FurionRestartResult Result { get; set; } = new(true, null);

        /// <summary>
        /// 调用次数
        /// </summary>
        public int Calls { get; private set; }

        /// <inheritdoc />
        public Task<FurionRestartResult> RestartAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Result);
        }

        /// <inheritdoc />
        public Task<FurionRestartResult> StopAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Result);
        }
    }

    /// <summary>
    /// 插件包目录的内存假实现
    /// </summary>
    /// <remarks>
    /// 插件标识到包流工厂的映射。
    /// 用 <c>Add</c> 登记插件，<c>OpenPackageAsync</c> 按标识取包。
    /// 未登记的标识返回空。
    /// </remarks>
    internal sealed class FakeCatalog : IFurionPluginCatalog
    {
        /// <summary>
        /// 插件标识到包流的映射
        /// </summary>
        private readonly Dictionary<string, Func<Stream>> _packages = new(StringComparer.Ordinal);

        /// <summary>
        /// 注册目录包
        /// </summary>
        /// <param name="pluginId">插件标识</param>
        /// <param name="manifest">插件清单</param>
        public void Add(string pluginId, FurionPluginManifest manifest) => Add(pluginId, () => PackageWithManifest(manifest));

        /// <summary>
        /// 注册目录包工厂
        /// </summary>
        /// <param name="pluginId">插件标识</param>
        /// <param name="factory">包流工厂</param>
        public void Add(string pluginId, Func<Stream> factory) => _packages[pluginId] = factory;

        /// <inheritdoc />
        public Task<Stream?> OpenPackageAsync(string pluginId, CancellationToken cancellationToken = default) => Task.FromResult(_packages.TryGetValue(pluginId, out var factory) ? factory() : null);
    }

    /// <summary>
    /// 路由分发测试用的插件注册中心假实现
    /// </summary>
    /// <remarks>
    /// 只读接口从内存记录清单取值，是否激活由委托决定。
    /// 安装卸载启用停用一律抛 <see cref="NotSupportedException" />。
    /// 注册中心生命周期方法都是空操作，不真卸任何插件。
    /// </remarks>
    internal sealed class FakeRouteRegistry : IFurionPluginRegistry, IFurionPluginRegistryLifecycle
    {
        /// <summary>
        /// 插件记录
        /// </summary>
        public List<FurionPluginRecord> Records { get; } = [];

        /// <summary>
        /// 激活状态判定委托
        /// </summary>
        public Func<string, bool> ActiveResolver { get; set; } = _ => true;

        /// <summary>
        /// 活跃管理控制台槽位记录
        /// </summary>
        /// <remarks>
        /// 为空时表示没有管理控制台占位者。
        /// </remarks>
        public FurionPluginRecord? AdminMount { get; set; }

        /// <summary>
        /// 活跃根前端槽位记录
        /// </summary>
        /// <remarks>
        /// 为空时表示没有根前端占位者。
        /// </remarks>
        public FurionPluginRecord? RootMount { get; set; }

        /// <inheritdoc />
        public FurionPluginRecord? FindActiveAdminMount() => AdminMount;

        /// <inheritdoc />
        public FurionPluginRecord? FindActiveRootMount() => RootMount;

        /// <inheritdoc />
        public IReadOnlyList<FurionPluginRecord> Installed => Records;

        /// <inheritdoc />
        public bool IsInstalled(string pluginId) => Records.Any(record => record.PluginId == pluginId);

        /// <inheritdoc />
        public FurionPluginRecord? Find(string pluginId) => Records.FirstOrDefault(record => record.PluginId == pluginId);

        /// <inheritdoc />
        public bool IsActive(string pluginId) => ActiveResolver(pluginId);

        /// <inheritdoc />
        public IReadOnlyList<string> FindDependents(string pluginId) => [];

        /// <inheritdoc />
        public IReadOnlyList<FurionPendingRestartInformation> PendingRestarts => [];

        /// <inheritdoc />
        public IReadOnlyList<string> PendingCleanup => [];

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> InstallAsync(Stream package, FurionInstallOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> UninstallAsync(string pluginId, FurionUninstallOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> EnableAsync(string pluginId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> DisableAsync(string pluginId, FurionDisableOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task InitializeAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public Task ActivatePendingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public Task SweepPendingCleanupAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public Task ShutdownAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        IReadOnlyList<FurionPluginCleanupDeadLetter> IFurionPluginQuery.AbandonedCleanups => throw new NotSupportedException("The test registry does not expose cleanup dead letters.");

        /// <inheritdoc />
        string IFurionPluginQuery.GetPublicPrefix(string pluginId) => throw new NotSupportedException("The test registry does not expose public prefixes.");

        /// <inheritdoc />
        string IFurionPluginQuery.GetFrontendPrefix(string pluginId) => throw new NotSupportedException("The test registry does not expose frontend prefixes.");

        /// <inheritdoc />
        Task<IReadOnlyList<FurionPluginRecord>> IFurionPluginLifecycleOperations.UpgradeAsync(Stream package, FurionInstallOptions? options, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support upgrades.");

        /// <inheritdoc />
        Task<IReadOnlyList<FurionPluginRecord>> IFurionPluginLifecycleOperations.ReloadAsync(string pluginId, FurionReloadOptions? options, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support reloads.");

        /// <inheritdoc />
        Task IFurionPluginLifecycleOperations.ProvisionLicenseAsync(string pluginId, string licenseDocument, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support license provisioning.");
    }

    /// <summary>
    /// 装配好大脑的真实宿主测试夹具
    /// </summary>
    /// <remarks>
    /// 暴露注册中心、运行宿主等关键服务。
    /// 自建临时目录随释放删除，调用方传入的目录不删。
    /// </remarks>
    /// <param name="app">已装配大脑的宿主应用</param>
    /// <param name="contentRoot">内容根目录</param>
    /// <param name="ownsRoot">是否随释放删除内容根目录</param>
    internal sealed class FurionTestApp(WebApplication app, string contentRoot, bool ownsRoot) : IAsyncDisposable, IDisposable
    {
        /// <summary>
        /// 宿主应用
        /// </summary>
        public WebApplication App { get; } = app;

        /// <summary>
        /// 插件注册中心
        /// </summary>
        public IFurionPluginRegistry Registry => App.Services.GetRequiredService<IFurionPluginRegistry>();

        /// <summary>
        /// 宿主内容根目录
        /// </summary>
        public string ContentRoot => contentRoot;

        /// <summary>
        /// 插件运行宿主
        /// </summary>
        public FurionPluginRuntimeHost RuntimeHost => (FurionPluginRuntimeHost)App.Services.GetRequiredService<IFurionPluginHost>();

        /// <summary>
        /// 动态服务注册表
        /// </summary>
        public FurionDynamicServiceRegistry DynamicRegistry => App.Services.GetRequiredService<FurionDynamicServiceRegistry>();

        /// <summary>
        /// 跨插件服务解析器
        /// </summary>
        public FurionCrossPluginResolver CrossPluginResolver => App.Services.GetRequiredService<FurionCrossPluginResolver>();

        /// <summary>
        /// 联网启动应用
        /// </summary>
        /// <param name="url">监听地址，默认本机随机端口</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <exception cref="TimeoutException">启动超过 30 秒时抛出</exception>
        /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
        public async Task StartAsync(string url = "http://127.0.0.1:0", CancellationToken cancellationToken = default)
        {
            App.Urls.Clear();
            App.Urls.Add(url);
            await App.StartBoundedAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// 停止并释放应用，删除自建目录
        /// </summary>
        /// <exception cref="TimeoutException">应用释放超过 60 秒或整体超过 90 秒时抛出</exception>
        public void Dispose()
        {
            DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(90)).GetAwaiter().GetResult();
        }

        /// <summary>
        /// 异步停止并释放应用，删除自建目录
        /// </summary>
        /// <exception cref="TimeoutException">应用释放超过 60 秒时抛出</exception>
        public async ValueTask DisposeAsync()
        {
            using var stopTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try
            {
                await App.StopAsync(stopTimeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                TestContext.Current!.Output.WriteError("Test host StopAsync exceeded the 60s disposal budget; continuing with DisposeAsync.");
            }
            catch (Exception exception)
            {
                TestContext.Current!.Output.WriteError("Test host StopAsync failed during disposal: " + exception);
            }

            try
            {
                await App.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(60)).ConfigureAwait(false);
            }
            catch (TimeoutException exception)
            {
                throw new TimeoutException("Test host disposal did not finish within 60 seconds; a hosted service or plugin disposal is stuck.", exception);
            }
            if (ownsRoot)
            {
                TryDeleteDirectory(contentRoot);
            }
        }
    }
}

/// <summary>
/// 测试宿主的限时启停扩展
/// </summary>
/// <remarks>
/// 宿主起不来或停不下时在固定上限内失败并指出阶段，测试不会挂到程序集超时。
/// </remarks>
internal static class TestHostLifecycleExtensions
{
    /// <summary>
    /// 启停默认上限，30 秒
    /// </summary>
    private static readonly TimeSpan s_defaultTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 限时启动宿主
    /// </summary>
    /// <param name="app">宿主应用</param>
    /// <param name="timeout">启动上限，空时默认 30 秒</param>
    /// <param name="cancellationToken">取消令牌，默认不取消</param>
    /// <exception cref="ArgumentNullException">宿主应用为空时抛出</exception>
    /// <exception cref="TimeoutException">启动超过上限时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public static async Task StartBoundedAsync(this WebApplication app, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(app);
        await AwaitBoundedAsync(app.StartAsync(cancellationToken), "start", timeout ?? s_defaultTimeout, cancellationToken).ConfigureAwait(false);
        TestHelpers.s_rootApps[app.Environment.ContentRootPath] = app;
    }

    /// <summary>
    /// 限时停止宿主
    /// </summary>
    /// <param name="app">宿主应用</param>
    /// <param name="timeout">停止上限，空时默认 30 秒</param>
    /// <param name="cancellationToken">取消令牌，默认不取消</param>
    /// <exception cref="ArgumentNullException">宿主应用为空时抛出</exception>
    /// <exception cref="TimeoutException">停止或释放超过上限时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public static async Task StopBoundedAsync(this WebApplication app, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(app);
        var bound = timeout ?? s_defaultTimeout;
        var contentRoot = app.Environment.ContentRootPath;
        await AwaitBoundedAsync(app.StopAsync(cancellationToken), "stop", bound, cancellationToken).ConfigureAwait(false);
        await AwaitBoundedAsync(app.DisposeAsync().AsTask(), "dispose", bound, cancellationToken).ConfigureAwait(false);
        TestHelpers.s_rootApps.TryRemove(contentRoot, out _);
    }

    /// <summary>
    /// 限时等待宿主操作
    /// </summary>
    /// <param name="operation">宿主操作任务</param>
    /// <param name="stage">阶段名，写进超时消息</param>
    /// <param name="timeout">等待上限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="TimeoutException">超过上限时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    private static async Task AwaitBoundedAsync(Task operation, string stage, TimeSpan timeout, CancellationToken cancellationToken)
    {
        try
        {
            await operation.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException exception)
        {
            throw new TimeoutException($"The test host did not {stage} within {timeout.TotalSeconds:0} second(s); a hosted service or plugin callback is stuck.", exception);
        }
    }
}
