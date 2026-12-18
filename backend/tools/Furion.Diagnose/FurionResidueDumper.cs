// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Diagnostics.NETCore.Client;
using Microsoft.Diagnostics.Runtime;
using Microsoft.Diagnostics.Runtime.Interfaces;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;

namespace Furion.Diagnose;

/// <summary>
/// 插件卸载残留的转储采集与 GC 根分析器
/// </summary>
/// <remarks>
/// 分析任意 Furion 宿主的内存转储，不加载不执行插件代码。
/// </remarks>
internal static partial class FurionResidueDumper
{
    /// <summary>
    /// 插件装载上下文的类型全名
    /// </summary>
    public const string LoadContextTypeName = "Furion.Plugins.Loading.FurionPluginLoadContext";

    /// <summary>
    /// 装载上下文里归属插件标识的字段名
    /// </summary>
    public const string LoadContextPluginIdFieldName = "_pluginId";

    /// <summary>
    /// 单次分析遍历对象图的上限
    /// </summary>
    private const long MaxVisitedObjects = 2_000_000;

    /// <summary>
    /// 每条根链最多展示的类型名帧数
    /// </summary>
    private const int MaxPathFrames = 12;

    /// <summary>
    /// 管理面残留端点路径
    /// </summary>
    private const string ResidueEndpoint = "/plugins/residue";

    /// <summary>
    /// 管理面待重启端点路径
    /// </summary>
    private const string PendingRestartsEndpoint = "/plugins/pending-restarts";

    /// <summary>
    /// 管理面插件列表端点路径
    /// </summary>
    private const string PluginsEndpoint = "/plugins";

    /// <summary>
    /// 管理面插件详情端点路径前缀
    /// </summary>
    private const string PluginDetailEndpointPrefix = "/plugins/";

    /// <summary>
    /// 匹配定时器 GC 根关键词
    /// </summary>
    /// <returns>定时器根因正则</returns>
    [GeneratedRegex("Timer|TimerHolder|TimerQueue", RegexOptions.CultureInvariant)]
    private static partial Regex TimerRootRegex();

    /// <summary>
    /// 匹配后台线程与线程池 GC 根关键词
    /// </summary>
    /// <returns>线程根因正则</returns>
    [GeneratedRegex(@"System\.Threading\.Thread|Threadpool|OS Thread|\bStack\b|\(thread",
        RegexOptions.CultureInvariant)]
    private static partial Regex ThreadRootRegex();

    /// <summary>
    /// 匹配异步闭包与执行上下文 GC 根关键词
    /// </summary>
    /// <returns>异步闭包根因正则</returns>
    [GeneratedRegex("AsyncLocal|ExecutionContext|AsyncTaskMethodBuilder", RegexOptions.CultureInvariant)]
    private static partial Regex AsyncClosureRootRegex();

    /// <summary>
    /// 匹配事件与委托 GC 根关键词
    /// </summary>
    /// <returns>委托根因正则</returns>
    [GeneratedRegex(@"EventHandler|System\.Action|System\.Func|Delegate", RegexOptions.CultureInvariant)]
    private static partial Regex DelegateRootRegex();

    /// <summary>
    /// 匹配静态字段与静态事件 GC 根关键词
    /// </summary>
    /// <returns>静态引用根因正则</returns>
    [GeneratedRegex("static|Static", RegexOptions.CultureInvariant)]
    private static partial Regex StaticRootRegex();

    /// <summary>
    /// 匹配钉住句柄 GC 根关键词
    /// </summary>
    /// <returns>钉住句柄根因正则</returns>
    [GeneratedRegex("Pinned|Pinning", RegexOptions.CultureInvariant)]
    private static partial Regex PinnedRootRegex();

    /// <summary>
    /// 匹配表达式树缓存 GC 根关键词
    /// </summary>
    /// <returns>表达式缓存根因正则</returns>
    [GeneratedRegex(@"System\.Linq\.Expressions|CacheDict|LightLambda|LambdaFactory", RegexOptions.CultureInvariant)]
    private static partial Regex ExpressionCacheRootRegex();

    /// <summary>
    /// 匹配运行时堆栈符号缓存 GC 根关键词
    /// </summary>
    /// <returns>堆栈符号缓存根因正则</returns>
    [GeneratedRegex("StackFrameHelper|s_stackTraceSymbolsCache", RegexOptions.CultureInvariant)]
    private static partial Regex StackTraceSymbolsRootRegex();

    /// <summary>
    /// 匹配事件监听器与事件源 GC 根关键词
    /// </summary>
    /// <returns>事件监听器根因正则</returns>
    [GeneratedRegex(
        @"System\.Diagnostics\.Tracing\.EventListener|System\.Diagnostics\.Tracing\.EventSource|m_EventSourceCreated",
        RegexOptions.CultureInvariant)]
    private static partial Regex EventListenersRootRegex();

    /// <summary>
    /// 匹配诊断监听器列表 GC 根关键词
    /// </summary>
    /// <returns>诊断监听器根因正则</returns>
    [GeneratedRegex("ActivityListener|ActivitySource|MeterListener|InstrumentPublished", RegexOptions.CultureInvariant)]
    private static partial Regex DiagnosticsListenersRootRegex();

    /// <summary>
    /// 匹配运行时强句柄直接指向装载上下文的 GC 根
    /// </summary>
    /// <returns>运行时强句柄根因正则</returns>
    [GeneratedRegex(@"^StrongHandle(\s\[pinned\])?\s+Furion\.Plugins\.Loading\.FurionPluginLoadContext$",
        RegexOptions.CultureInvariant)]
    private static partial Regex RuntimeStrongHandleRootRegex();

    /// <summary>
    /// 匹配序列化器元数据缓存 GC 根关键词
    /// </summary>
    /// <returns>序列化缓存根因正则</returns>
    [GeneratedRegex(
        "JsonSerializerOptionsUpdateHandler|DefaultJsonTypeInfoResolver|ReflectionEmitCachingMemberAccessor|Newtonsoft\\.Json|DefaultSerializationBinder|JsonTypeReflector",
        RegexOptions.CultureInvariant)]
    private static partial Regex SerializerCacheRootRegex();

    /// <summary>
    /// GC 根关键词到根因与修复建议的归类规则
    /// </summary>
    private static readonly (Regex Pattern, string Cause, string Fix)[] s_rootRules =
    [
        (RuntimeStrongHandleRootRegex(),
            "The runtime itself holds a strong handle to the plugin load context.",
            "Runtime strong handles are created for types that are still in use and have no public release API. The plugin load context can only be released by restarting the host."),
        (TimerRootRegex(),
            "A Timer is still running and keeps a plugin object alive.",
            "Dispose timers when the plugin unloads (IAsyncDisposable/IDisposable or a cache anchor)."),
        (ThreadRootRegex(),
            "A background thread or thread-pool work item is still running plugin code.",
            "Stop background work in StopAsync and honor the cancellation token; never run non-cancellable loops."),
        (AsyncClosureRootRegex(),
            "An async closure or AsyncLocal value captured a plugin object.",
            "Clear AsyncLocal values and avoid long-lived host caches capturing plugin types."),
        (DelegateRootRegex(),
            "An event handler or delegate subscribed to a host or third-party event was not removed.",
            "Unsubscribe host or third-party events on unload, or register an IFurionCacheAnchor to clear the cache."),
        (StaticRootRegex(),
            "A static field or static event holds a plugin object.",
            "Avoid static references to plugin instances; clear static caches and events on unload via a cache anchor."),
        (PinnedRootRegex(),
            "A pinned handle keeps plugin memory reachable.",
            "Release pinned buffers, such as byte arrays passed to native interop, on unload."),
        (ExpressionCacheRootRegex(),
            "The runtime expression tree cache holds a plugin type.",
            "Runtime expression caches live in runtime-internal locked dictionaries that cannot be cleared from outside; restart the host."),
        (SerializerCacheRootRegex(),
            "A serializer metadata cache holds a plugin type.",
            "System.Text.Json caches are evicted by the json cache anchor; Json.NET caches are evicted by the jsonnet anchor. Restart the host if it persists."),
        (StackTraceSymbolsRootRegex(),
            "The runtime stack-trace symbol cache holds a plugin assembly.",
            "The runtime stack-trace symbol cache lives in runtime internals and has no safe public cleanup API; restart the host."),
        (EventListenersRootRegex(),
            "A runtime event listener or event source table holds the plugin type.",
            "The event-listeners anchor disposes plugin listeners and event sources; restart the host if it persists."),
        (DiagnosticsListenersRootRegex(),
            "A diagnostics listener list holds plugin callbacks.",
            "The diagnostics-listeners anchor removes plugin listeners from ActivitySource and MeterListener; restart the host if it persists.")
    ];

    /// <summary>
    /// 解析可附加的 .NET 进程号
    /// </summary>
    /// <param name="processName">进程名，可不带扩展名，与进程号二选一</param>
    /// <param name="processId">进程号，优先于进程名</param>
    /// <returns>可附加的进程号，未找到时为空</returns>
    public static int? ResolveProcessId(string? processName, int? processId)
    {
        var published = DiagnosticsClient.GetPublishedProcesses().ToHashSet();
        if (processId is { } id)
        {
            return published.Contains(id) ? id : null;
        }

        if (string.IsNullOrWhiteSpace(processName))
        {
            return null;
        }

        foreach (var process in Process.GetProcessesByName(processName))
        {
            if (published.Contains(process.Id))
            {
                return process.Id;
            }
        }

        return null;
    }

    /// <summary>
    /// 判断是否加载 Furion 运行时模块
    /// </summary>
    /// <param name="runtime">转储的托管运行时</param>
    /// <returns>存在 Furion 模块时返回真</returns>
    private static bool ContainsFurionModule(ClrRuntime runtime)
    {
        foreach (var module in runtime.EnumerateModules())
        {
            if (module.AssemblyName is { } name && name.StartsWith("Furion", StringComparison.Ordinal))
            {
                return true;
            }

            var path = module.Name;
            if (!string.IsNullOrEmpty(path)
                && Path.GetFileNameWithoutExtension(path) is { } fileName
                && fileName.StartsWith("Furion", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 判断是否还有指定插件的已加载模块
    /// </summary>
    /// <param name="runtime">托管运行时</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>有指定插件的已加载模块时返回真</returns>
    private static bool HasLoadedModuleOf(ClrRuntime runtime, string pluginId)
    {
        var slashMarker = "/" + pluginId + "/";
        var backslashMarker = "\\" + pluginId + "\\";
        foreach (var module in runtime.EnumerateModules())
        {
            var name = module.Name;
            if (!string.IsNullOrEmpty(name)
                && (name!.Contains(slashMarker, StringComparison.Ordinal) ||
                    name.Contains(backslashMarker, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 采集目标进程的全量转储
    /// </summary>
    /// <param name="processId">目标进程号</param>
    /// <param name="outputDir">转储输出目录，不存在时创建</param>
    /// <returns>转储文件完整路径</returns>
    public static string CollectFullDump(int processId, string outputDir)
    {
        var created = !Directory.Exists(outputDir);
        Directory.CreateDirectory(outputDir);
        if (created)
        {
            RestrictToCurrentUser(outputDir, directory: true);
        }

        var dumpPath = Path.Combine(outputDir, $"residue-{processId}-{DateTime.UtcNow:yyyyMMddHHmmssfff}.dmp");
        var client = new DiagnosticsClient(processId);
        client.WriteDump(DumpType.Full, dumpPath, logDumpGeneration: false);
        RestrictToCurrentUser(dumpPath, directory: false);
        return dumpPath;
    }

    /// <summary>
    /// 把转储目录或文件权限收窄到当前用户
    /// </summary>
    /// <remarks>
    /// 转储含进程完整内存，可能包含令牌、连接串与业务数据。
    /// Windows 只保留当前用户访问，Unix 收紧为 0700 目录与 0600 文件。
    /// 收紧失败只忽略，不阻断诊断。
    /// </remarks>
    /// <param name="path">目录或文件路径</param>
    /// <param name="directory">是否为目录</param>
    private static void RestrictToCurrentUser(string path, bool directory)
    {
        if (OperatingSystem.IsWindows())
        {
            RestrictWindowsAcl(path, directory);
            return;
        }

        try
        {
            var mode = directory
                ? UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                : UnixFileMode.UserRead | UnixFileMode.UserWrite;
            File.SetUnixFileMode(path, mode);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
        }
    }

    /// <summary>
    /// 收窄 Windows 转储的访问规则
    /// </summary>
    /// <remarks>
    /// 移除继承的访问规则，只保留当前用户完全控制。
    /// 取不到当前用户或系统拒绝修改时忽略，不阻断诊断。
    /// </remarks>
    /// <param name="path">目录或文件路径</param>
    /// <param name="directory">是否为目录</param>
    [SupportedOSPlatform("windows")]
    private static void RestrictWindowsAcl(string path, bool directory)
    {
        try
        {
            var user = WindowsIdentity.GetCurrent().User;
            if (user is null)
            {
                return;
            }

            if (directory)
            {
                var security = new DirectorySecurity();
                security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
                security.AddAccessRule(new FileSystemAccessRule(
                    user,
                    FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow));
                new DirectoryInfo(path).SetAccessControl(security);
                return;
            }

            var fileSecurity = new FileSecurity();
            fileSecurity.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            fileSecurity.AddAccessRule(new FileSystemAccessRule(user, FileSystemRights.FullControl,
                AccessControlType.Allow));
            new FileInfo(path).SetAccessControl(fileSecurity);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException
                                       or InvalidOperationException)
        {
        }
    }

    /// <summary>
    /// 读取管理面的残留报告
    /// </summary>
    /// <remarks>
    /// 每个插件保留最近一份残留报告，宿主重启后清空。
    /// </remarks>
    /// <param name="httpBase">管理面基地址，含管理台挂载前缀，为空时不请求</param>
    /// <param name="bearerToken">读取端点所需访问令牌，默认空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>管理面返回的原始文本，取不到时为空</returns>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public static async Task<string?> TryFetchManagementReportAsync(string? httpBase, string? bearerToken = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(httpBase))
        {
            return null;
        }

        try
        {
            using var client = new ToolManagementClient(httpBase, bearerToken, TimeSpan.FromSeconds(5));
            var response = await client.GetAsync("/plugins/residue", cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode ? response.Body : null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 分析转储判定插件残留并定位 GC 根
    /// </summary>
    /// <remarks>
    /// 仅做只读分析，不加载插件代码。
    /// 转储无效、无运行时或找不到 GC 根链时返回 <see cref="FurionResidueVerdict.Failed" />。
    /// 其他情况按存活上下文与管理面证据判定。
    /// </remarks>
    /// <param name="dumpPath">全量转储路径</param>
    /// <param name="maxContexts">最多定位引用链的装载上下文数量</param>
    /// <param name="managementReport">管理面残留报告原文，默认空</param>
    /// <param name="pluginId">目标插件标识，默认空时统计全部装载上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>诊断结果</returns>
    /// <exception cref="ArgumentNullException">转储路径为 null 时抛出</exception>
    /// <exception cref="ArgumentException">转储路径为空或只含空白时抛出</exception>
    /// <exception cref="InvalidOperationException">文件不是有效的 .NET 转储时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public static FurionResidueFinding AnalyzeDump(string dumpPath, int maxContexts, string? managementReport = null,
        string? pluginId = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dumpPath);
        if (!File.Exists(dumpPath))
        {
            return new FurionResidueFinding(FurionResidueVerdict.Failed, dumpPath, 0,
                managementReport: managementReport, failureReason: "The dump file does not exist.");
        }

        if (new FileInfo(dumpPath).Length == 0)
        {
            return new FurionResidueFinding(FurionResidueVerdict.Failed, dumpPath, 0,
                managementReport: managementReport, failureReason: "The dump file is empty.");
        }

        DataTarget dataTarget;
        try
        {
            dataTarget = DataTarget.LoadDump(dumpPath);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            throw new InvalidOperationException("The file is not a valid .NET crash dump: " + exception.Message,
                exception);
        }

        using var target = dataTarget;
        var versions = ((IDataTarget)dataTarget).ClrVersions;
        if (versions.Length == 0)
        {
            return new FurionResidueFinding(FurionResidueVerdict.Failed, dumpPath, 0,
                managementReport: managementReport, failureReason: "The dump contains no managed runtime.");
        }

        var runtime = (ClrRuntime)versions[0].CreateRuntime();
        var heap = runtime.Heap;
        if (!ContainsFurionModule(runtime))
        {
            return new FurionResidueFinding(
                FurionResidueVerdict.Failed,
                dumpPath,
                0,
                managementReport: managementReport,
                failureReason:
                "The dump contains no Furion runtime module. Point --pid or --dump at a process that runs Furion; a dump without Furion cannot prove zero residue.");
        }

        var targets = new HashSet<ulong>();
        var contextCount = 0;
        var attributedCount = 0;
        foreach (var obj in heap.EnumerateObjects())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (obj.Type?.Name != LoadContextTypeName)
            {
                continue;
            }

            contextCount++;
            var owner = ReadPluginId(obj);
            if (owner is not null)
            {
                attributedCount++;
            }

            if (pluginId is not null && !string.Equals(owner, pluginId, StringComparison.Ordinal))
            {
                continue;
            }

            targets.Add(obj.Address);
        }

        if (pluginId is not null && contextCount > 0 && attributedCount == 0)
        {
            return new FurionResidueFinding(FurionResidueVerdict.Failed, dumpPath, 0,
                managementReport: managementReport,
                failureReason: "Plugin load contexts exist in the dump but none carries an attributable plugin id.");
        }

        if (pluginId is not null && targets.Count == 0 && HasLoadedModuleOf(runtime, pluginId))
        {
            return new FurionResidueFinding(FurionResidueVerdict.Failed, dumpPath, 0,
                managementReport: managementReport,
                failureReason:
                $"Plugin '{pluginId}' assembly is loaded but its collectible load context is absent from the dump.");
        }

        if (targets.Count == 0)
        {
            return ClassifyNoLiveContexts(dumpPath, managementReport, pluginId);
        }

        if (pluginId is null)
        {
            return new FurionResidueFinding(
                FurionResidueVerdict.Inconclusive,
                dumpPath,
                targets.Count,
                managementReport: managementReport,
                failureReason:
                $"{targets.Count} live plugin load context(s) were found, but no target plugin id was supplied; pass --plugin-id to tell unloaded residue from plugins that are still running.");
        }

        var (chains, causes) = FindRootChains(heap, targets, maxContexts, cancellationToken);
        return chains.Count == 0
            ? new FurionResidueFinding(FurionResidueVerdict.Failed, dumpPath, targets.Count,
                managementReport: managementReport,
                failureReason:
                "Live plugin load contexts were found but no GC root chain could be resolved within the traversal limit.")
            : new FurionResidueFinding(FurionResidueVerdict.LiveContexts, dumpPath, targets.Count, chains, causes,
                managementReport);
    }

    /// <summary>
    /// 没有存活装载上下文时的判定
    /// </summary>
    /// <remarks>
    /// 目标插件无存活上下文且有管理面干净证据时返回零残留。
    /// 其他情况返回无法归因。
    /// </remarks>
    /// <param name="dumpPath">全量转储路径</param>
    /// <param name="managementReport">管理面残留报告原文，默认空</param>
    /// <param name="pluginId">目标插件标识，默认空时统计全部装载上下文</param>
    /// <returns>残留判定结果</returns>
    /// <exception cref="ArgumentNullException">转储路径为 null 时抛出</exception>
    /// <exception cref="ArgumentException">转储路径为空或只含空白时抛出</exception>
    public static FurionResidueFinding ClassifyNoLiveContexts(string dumpPath, string? managementReport = null, string? pluginId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dumpPath);
        if (pluginId is not null && HasManagementCleanEvidence(managementReport, pluginId))
        {
            return new FurionResidueFinding(
                FurionResidueVerdict.Clean,
                dumpPath,
                0,
                managementReport: managementReport,
                failureReason: $"No live load context remains for plugin '{pluginId}' and its management residue report is clean.");
        }

        return new FurionResidueFinding(
            FurionResidueVerdict.Inconclusive,
            dumpPath,
            0,
            managementReport: managementReport,
            failureReason: pluginId is null
                ? "The dump contains no live plugin load context, but a dump without a target plugin id cannot prove that no plugin was ever loaded and unloaded; pass --plugin-id or use the management residue report."
                : $"The dump contains no live load context of plugin '{pluginId}', but absence in one dump cannot prove the plugin was never loaded and unloaded; verify with a dump taken after activation and deactivation.");
    }

    /// <summary>
    /// 找出锚定每个装载上下文的 GC 根引用链
    /// </summary>
    /// <param name="heap">转储堆</param>
    /// <param name="targets">装载上下文地址集合</param>
    /// <param name="maxContexts">最多输出的引用链数量</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>引用链与去重后的根因及修复建议</returns>
    private static (IReadOnlyList<FurionResidueChain> Chains, IReadOnlyList<FurionResidueCause> Causes) FindRootChains(
        ClrHeap heap, HashSet<ulong> targets, int maxContexts, CancellationToken cancellationToken)
    {
        var roots = heap.EnumerateRoots().Where(static root => root.Object.IsValid).ToList();
        var parent = new Dictionary<ulong, ulong>();
        var rootByAddress = new Dictionary<ulong, ClrRoot>();
        var queue = new Queue<ulong>();
        var hits = new Dictionary<ulong, ulong>();
        var wanted = Math.Min(targets.Count, Math.Max(1, maxContexts));
        foreach (var root in roots)
        {
            var address = root.Object.Address;
            if (!parent.TryAdd(address, 0))
            {
                continue;
            }

            rootByAddress[address] = root;
            if (targets.Contains(address) && hits.Count < wanted)
            {
                _ = hits.TryAdd(address, address);
                continue;
            }

            queue.Enqueue(address);
        }

        long visited = 0;
        while (queue.Count > 0 && hits.Count < wanted && visited < MaxVisitedObjects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var address = queue.Dequeue();
            ClrObject current;
            try
            {
                current = heap.GetObject(address);
            }
            catch
            {
                continue;
            }

            if (!current.IsValid)
            {
                continue;
            }

            IEnumerable<ClrObject> references;
            try
            {
                references = current.EnumerateReferences(false, false);
            }
            catch
            {
                continue;
            }

            foreach (var reference in references)
            {
                var child = reference.Address;
                if (child == 0)
                {
                    continue;
                }

                if (targets.Contains(child) && hits.TryAdd(child, address))
                {
                    if (hits.Count >= wanted)
                    {
                        break;
                    }
                }

                if (parent.TryAdd(child, address))
                {
                    queue.Enqueue(child);
                }
            }

            visited++;
        }

        var chains = new List<FurionResidueChain>();
        var seenCauses = new HashSet<string>(StringComparer.Ordinal);
        var causes = new List<FurionResidueCause>();
        foreach (var hit in hits)
        {
            var root = WalkToRoot(hit.Value, parent, rootByAddress);
            var path = BuildPath(heap, root.Key, hit.Value, hit.Key, parent);
            chains.Add(new FurionResidueChain(DescribeRoot(root.Value), path));
            Classify(root.Value, path, seenCauses, causes);
        }

        return (chains, causes);
    }

    /// <summary>
    /// 找出引用链的 GC 根地址
    /// </summary>
    /// <param name="start">命中目标的前驱地址</param>
    /// <param name="parent">地址到前驱的映射，根的前驱为 0</param>
    /// <param name="rootByAddress">根地址到根信息的映射</param>
    /// <returns>根地址，以及可能为空的根信息</returns>
    private static KeyValuePair<ulong, ClrRoot?> WalkToRoot(ulong start, Dictionary<ulong, ulong> parent,
        Dictionary<ulong, ClrRoot> rootByAddress)
    {
        var current = start;
        var guard = 0;
        while (parent.TryGetValue(current, out var previous) && previous != 0 && guard < MaxPathFrames * 4)
        {
            current = previous;
            guard++;
        }

        var root = rootByAddress.GetValueOrDefault(current);
        return new KeyValuePair<ulong, ClrRoot?>(current, root);
    }

    /// <summary>
    /// 构造 GC 根到装载上下文的类型名链
    /// </summary>
    /// <param name="heap">转储堆</param>
    /// <param name="rootAddress">GC 根地址</param>
    /// <param name="predecessor">命中装载上下文的前驱地址</param>
    /// <param name="target">命中的装载上下文地址</param>
    /// <param name="parent">地址到前驱的映射，根的前驱为 0</param>
    /// <returns>类型名引用链</returns>
    private static IReadOnlyList<string> BuildPath(ClrHeap heap, ulong rootAddress, ulong predecessor, ulong target,
        Dictionary<ulong, ulong> parent)
    {
        var reverse = new List<string> { LoadContextTypeName };
        if (predecessor == 0 || predecessor == target)
        {
            return reverse;
        }

        var current = predecessor;
        var guard = 0;
        while (current != 0 && guard < MaxPathFrames)
        {
            reverse.Add(TypeNameOf(heap, current));
            if (current == rootAddress || !parent.TryGetValue(current, out var previous) || previous == 0)
            {
                break;
            }

            current = previous;
            guard++;
        }

        reverse.Reverse();
        return reverse;
    }

    /// <summary>
    /// 读取对象类型名，损坏时返回占位文本
    /// </summary>
    /// <param name="heap">转储堆</param>
    /// <param name="address">对象地址</param>
    /// <returns>类型名</returns>
    private static string TypeNameOf(ClrHeap heap, ulong address)
    {
        try
        {
            return heap.GetObject(address).Type?.Name ?? "<unknown>";
        }
        catch
        {
            return "<unknown>";
        }
    }

    /// <summary>
    /// 生成 GC 根的可读描述
    /// </summary>
    /// <param name="root">GC 根，可能为空</param>
    /// <returns>英文根描述</returns>
    private static string DescribeRoot(ClrRoot? root)
    {
        if (root is null)
        {
            return "Unclassified GC root";
        }

        var description = root.RootKind.ToString();
        if (root.IsPinned)
        {
            description += " [pinned]";
        }

        return description;
    }

    /// <summary>
    /// 匹配根因规则并去重收集
    /// </summary>
    /// <param name="root">GC 根</param>
    /// <param name="path">类型名引用链</param>
    /// <param name="seenCauses">已收集根因文本</param>
    /// <param name="causes">根因收集列表</param>
    private static void Classify(ClrRoot? root, IReadOnlyList<string> path, HashSet<string> seenCauses,
        List<FurionResidueCause> causes)
    {
        var haystack = DescribeRoot(root) + " " + string.Join(' ', path);
        foreach (var cause in ClassifyPath(haystack))
        {
            if (seenCauses.Add(cause.Cause))
            {
                causes.Add(cause);
            }
        }
    }

    /// <summary>
    /// 按根描述与引用链文本匹配根因规则
    /// </summary>
    /// <param name="haystack">根描述与引用链文本</param>
    /// <returns>命中的根因列表，按规则顺序去重</returns>
    /// <exception cref="ArgumentNullException">根描述与引用链文本为空时抛出</exception>
    internal static IReadOnlyList<FurionResidueCause> ClassifyPath(string haystack)
    {
        ArgumentNullException.ThrowIfNull(haystack);

        var causes = new List<FurionResidueCause>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (pattern, cause, fix) in s_rootRules)
        {
            if (pattern.IsMatch(haystack) && seen.Add(cause))
            {
                causes.Add(new FurionResidueCause(cause, fix));
            }
        }

        return causes;
    }
}
