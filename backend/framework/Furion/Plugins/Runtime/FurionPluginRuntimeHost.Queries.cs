// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Documentation;
using Furion.Plugins.Registry;
using Furion.Plugins.Residue;
using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using System.Xml.XPath;

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件运行时宿主的状态查询与文档快照
/// </summary>
internal sealed partial class FurionPluginRuntimeHost
{
    /// <summary>
    /// 宿主应用文档合并名
    /// </summary>
    private const string ApplicationDocumentName = "furion-application";

    /// <inheritdoc />
    public Assembly? GetAssembly(string pluginId) =>
        _runtimes.TryGetValue(pluginId, out var runtime) ? runtime.Assembly : null;

    /// <inheritdoc />
    public IReadOnlyList<FurionActivePluginSnapshot> GetAssemblies() =>
    [
        .. _runtimes.Select(static pair =>
            new FurionActivePluginSnapshot(pair.Key, pair.Value.Manifest.Version, pair.Value.Assembly.GetName().Name ?? string.Empty))
    ];

    /// <summary>
    /// 创建宿主与已启用插件的合并文档快照
    /// </summary>
    /// <returns>包含调用时全部成员的文档快照</returns>
    private XPathDocument CreateApplicationDocumentSnapshot()
    {
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { AppContext.BaseDirectory };
        CollectRuntimeDirectories(directories);
        return FurionPluginDocumentMerger.Build(ApplicationDocumentName, directories);
    }

    /// <summary>
    /// 创建指定插件的合并 XML 文档
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>
    /// 包含插件全部成员的文档
    /// 插件未运行时为空文档
    /// </returns>
    private XPathDocument CreatePluginDocumentSnapshot(string pluginId)
    {
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (_runtimes.TryGetValue(pluginId, out var runtime))
        {
            var location = TryGetLocation(runtime.Assembly);
            if (!string.IsNullOrEmpty(location))
            {
                AddDocumentDirectory(directories, Path.GetDirectoryName(location));
            }
        }

        return FurionPluginDocumentMerger.Build(pluginId, directories);
    }

    /// <summary>
    /// 收集全部运行时程序集所在目录
    /// </summary>
    /// <param name="directories">目录集合</param>
    private void CollectRuntimeDirectories(HashSet<string> directories)
    {
        foreach (var runtime in _runtimes.Values)
        {
            var location = TryGetLocation(runtime.Assembly);
            if (!string.IsNullOrEmpty(location))
            {
                AddDocumentDirectory(directories, Path.GetDirectoryName(location));
            }
        }
    }

    /// <inheritdoc />
    public object? GetPlugin(string pluginId) => _runtimes.TryGetValue(pluginId, out var runtime) ? runtime.Instance : null;

    /// <inheritdoc />
    public bool IsQuarantined(string pluginId) => _quarantined.ContainsKey(pluginId);

    /// <inheritdoc />
    public FurionPluginActivationFailure? ConsumeActivationAttempt(string pluginId)
        => _failedActivations.TryRemove(pluginId, out var failure) ? failure : null;

    /// <summary>
    /// 把推迟卸载的插件登记为待重启并隔离
    /// </summary>
    /// <remarks>
    /// 装载上下文保留到宿主重启。
    /// 登记后同一插件不会再次装载，进程内始终只有一份副本与一份注册。
    /// </remarks>
    /// <param name="record">插件记录</param>
    private void QuarantineAfterTimeout(FurionPluginRecord record)
    {
        _quarantined[record.PluginId] = 0;
        var contextReference = _failedActivations.TryGetValue(record.PluginId, out var failure) ? failure.LoadContextReference : null;
        _services.GetService<FurionPendingLedger>()?.RegisterRestart(record.PluginId, record.Manifest.Version, FurionDefaults.PendingRestartReasonUnload);
        var logger = _loggerFactory.CreateLogger(FurionLogCategories.ForPlugin(record.PluginId));
        PublishQuarantineDiagnosis(_services.GetService<FurionPluginResidueDiagnoser>(), record.PluginId, contextReference, logger);
        logger.LogWarning(
            "Plugin {PluginId} timed out while running plugin code; its load context stays loaded until the host restarts and the plugin is marked restart-pending.",
            record.PluginId);
    }

    /// <summary>
    /// 为隔离的装载上下文发布待重启残留报告
    /// </summary>
    /// <remarks>
    /// 装载上下文未当场回收，探针列出钉住装载上下文的来源。
    /// 诊断失败不影响隔离登记与待重启条目。
    /// </remarks>
    /// <param name="diagnoser">残留诊断器</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="contextReference">隔离的装载上下文弱引用</param>
    /// <param name="logger">日志记录器</param>
    internal static void PublishQuarantineDiagnosis(FurionPluginResidueDiagnoser? diagnoser, string pluginId, WeakReference<AssemblyLoadContext>? contextReference, ILogger logger)
    {
        if (diagnoser is null || contextReference is null)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                var report = await diagnoser.RecordUnloadRestartPendingAsync(pluginId, contextReference, CancellationToken.None).ConfigureAwait(false);
                logger.LogDebug("Residue probe of quarantined plugin {PluginId} finished with status {Status}.", pluginId, report.Status);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Residue diagnosis of quarantined plugin {PluginId} failed; the restart-pending entry stays.", pluginId);
            }
        });
    }

    /// <summary>
    /// 按插件绑定的文档快照查询面
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="host">插件运行时宿主</param>
    private sealed class FurionPluginDocumentationAdapter(string pluginId, FurionPluginRuntimeHost host) : IFurionPluginDocumentation
    {
        /// <inheritdoc />
        public XPathDocument CreateOwnDocumentSnapshot() => host.CreatePluginDocumentSnapshot(pluginId);

        /// <inheritdoc />
        public XPathDocument CreateApplicationDocumentSnapshot() => host.CreateApplicationDocumentSnapshot();
    }

    /// <summary>
    /// 豁免当前插件请求的取消与排空等待
    /// </summary>
    /// <remarks>
    /// 插件升级自身时，发起升级的请求不受批量取消影响，停用也不等发起方退出。
    /// 非插件请求或请求序号缺失时返回空，不做任何豁免。
    /// </remarks>
    /// <param name="tracker">在处理请求跟踪器</param>
    /// <param name="pluginId">被停用的插件标识</param>
    /// <param name="requestId">当前请求序号，未豁免时为零</param>
    /// <returns>复位豁免标记的句柄，未豁免时为空</returns>
    private IDisposable? TryExemptCurrentRequest(FurionPluginRequestTracker tracker, string pluginId, out long requestId)
    {
        requestId = 0;
        if (_services.GetService<IHttpContextAccessor>()?.HttpContext is not { } httpContext)
        {
            return null;
        }

        if (httpContext.GetEndpoint()?.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is not { } endpointMetadata
            || !string.Equals(endpointMetadata.PluginId, pluginId, StringComparison.Ordinal))
        {
            return null;
        }

        if (httpContext.Items.TryGetValue(FurionPluginRequestTrackingMiddleware.RequestIdentityItemKey, out var value) && value is long currentRequestId)
        {
            requestId = currentRequestId;
            return tracker.ExemptCurrent(currentRequestId, pluginId);
        }

        return null;
    }

    /// <summary>
    /// 加入 XML 文档目录
    /// </summary>
    /// <param name="directories">目录集合</param>
    /// <param name="directory">候选目录，空时忽略</param>
    private static void AddDocumentDirectory(HashSet<string> directories, string? directory)
    {
        if (!string.IsNullOrWhiteSpace(directory))
        {
            directories.Add(Path.GetFullPath(directory));
        }
    }

    /// <summary>
    /// 获取程序集文件位置
    /// </summary>
    /// <param name="assembly">程序集</param>
    /// <returns>文件绝对路径，无法获取时为空</returns>
    private static string? TryGetLocation(Assembly assembly)
    {
        try
        {
            return assembly.Location;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }
}
