// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using System.Buffers.Text;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Threading.Channels;

namespace Furion.Plugins.Runtime.ExternalProcess;

/// <summary>
/// 进程型插件宿主
/// </summary>
/// <remarks>
/// 启动时分配本机回环端口并拉起子进程，健康探测超时算启动失败。
/// 停止时发送优雅退出请求，超时后终止整棵进程树。
/// 所有等待都有期限，单个插件卡住不会拖死宿主。
/// </remarks>
/// <param name="environment">宿主环境</param>
/// <param name="options">大脑选项</param>
/// <param name="loggerFactory">日志工厂</param>
/// <param name="logger">本宿主日志记录器</param>
/// <param name="runtimeObservation">进程运行信息查询面</param>
/// <param name="eventBus">事件总线，默认空时事件桥缺席</param>
/// <param name="timeProvider">时间提供器，默认空时用系统时钟</param>
/// <param name="tenant">租户上下文，默认空时事件信封不带租户</param>
internal sealed partial class FurionExternalProcessHost(
    IHostEnvironment environment,
    FurionOptions options,
    ILoggerFactory loggerFactory,
    ILogger<FurionExternalProcessHost> logger,
    IFurionProcessRuntimeObservation runtimeObservation,
    FurionEventBus? eventBus = null,
    TimeProvider? timeProvider = null,
    IFurionTenant? tenant = null) : IDisposable
{
    /// <summary>
    /// 进程退出后的状态收尾回调
    /// </summary>
    /// <remarks>
    /// 宿主在意外退出后调用，调用方改写记录并发布事件。
    /// </remarks>
    public Func<string, int, Task>? UnexpectedExitHandler { get; set; }

    /// <summary>
    /// 未声明健康探针时使用的默认探针
    /// </summary>
    private static readonly FurionPluginProcessHealth s_defaultHealth = new();

    /// <summary>
    /// 事件桥推送超时，10 秒
    /// </summary>
    /// <remarks>
    /// 超时或失败即放弃，不重发。
    /// </remarks>
    private static readonly TimeSpan s_eventPushTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// 共享 HTTP 客户端
    /// </summary>
    /// <remarks>
    /// 不跟随重定向，连接限时 2 秒。
    /// </remarks>
    private readonly HttpClient _httpClient = new(new SocketsHttpHandler { AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(2) });

    /// <summary>
    /// 时间提供器
    /// </summary>
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    /// <summary>
    /// 运行中的进程条目
    /// </summary>
    private readonly Dictionary<string, FurionExternalProcessEntry> _entries = new(StringComparer.Ordinal);

    /// <summary>
    /// 运行中进程条目表与槽位索引的同步锁
    /// </summary>
    private readonly Lock _entriesSync = new();

    /// <summary>
    /// 停止全部进程型插件的调用次数
    /// </summary>
    private int _stopAllCalls;

    /// <summary>
    /// 停止全部进程型插件的调用次数
    /// </summary>
    internal int StopAllCallCount => Volatile.Read(ref _stopAllCalls);

    /// <summary>
    /// 管理槽与根槽的进程条目索引
    /// </summary>
    private readonly Dictionary<FurionPluginMountSlot, FurionExternalProcessEntry> _slotEntries = [];

    /// <summary>
    /// 启动进程型插件
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">插件记录为空时抛出</exception>
    /// <exception cref="ArgumentException">记录不是进程型插件时抛出</exception>
    /// <exception cref="InvalidOperationException">进程句柄为空时抛出</exception>
    /// <exception cref="FurionPluginOperationException">插件已在运行、挂载槽被占用、启动失败或健康超时时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出，子进程随即终止并释放</exception>
    public async Task ActivateAsync(FurionPluginRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        var process = record.Manifest.Process ?? throw new ArgumentException("The record is not an external-process plugin.", nameof(record));
        var publicBasePath = ResolvePublicBasePath(record);
        var startupTimeoutSeconds = ApplyTimeoutLimit(process.StartupTimeoutSeconds, options.PluginHost.StartupTimeout, "startup", record.PluginId);

        var ports = AllocatePorts(process.Ports.Count == 0 ? [new FurionPluginProcessPort { Name = s_defaultHealth.Port }] : process.Ports);
        var channelToken = Base64.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var childEnvironment = BuildEnvironment(process, record, ports, channelToken);

        var startInfo = CreateStartInfo(record, process, childEnvironment);
        if (FurionUnixProcessLifetime.TryWrapWithSessionLeader(startInfo))
        {
            logger.LogDebug("Plugin process {PluginId} is started through the session leader so it owns its process group before exec.", record.PluginId);
        }
        else if (OperatingSystem.IsLinux())
        {
            logger.LogWarning("The session leader launcher could not be located; plugin process {PluginId} falls back to the managed whole-tree termination unless its startup hook creates the process group.", record.PluginId);
        }

        lock (_entriesSync)
        {
            if (_entries.TryGetValue(record.PluginId, out var runningEntry) && !runningEntry.HasExitedSafely())
            {
                throw FurionPluginOperationException.ProcessAlreadyRunning(record.PluginId);
            }

            if (record.Manifest.MountAt is FurionPluginMountSlot.Root or FurionPluginMountSlot.Admin
                && _slotEntries.TryGetValue(record.Manifest.MountAt, out var slotOccupant)
                && !slotOccupant.HasExitedSafely())
            {
                throw record.Manifest.MountAt is FurionPluginMountSlot.Root
                    ? FurionPluginOperationException.RootMountOccupied(slotOccupant.PluginId)
                    : FurionPluginOperationException.AdminMountOccupied(slotOccupant.PluginId);
            }
        }

        Process? child = null;
        FurionExternalProcessEntry entry;
        try
        {
            child = Process.Start(startInfo) ?? throw new InvalidOperationException("The process handle is null.");
            var mainPort = ports.TryGetValue(FurionPluginProcessDefaults.MainPortName, out var allocatedMainPort) ? allocatedMainPort : ports.Values.FirstOrDefault();
            entry = new FurionExternalProcessEntry(record.PluginId, child, mainPort, loggerFactory.CreateLogger($"Furion.ExternalPlugin.{record.PluginId}"), loggerFactory, _timeProvider, channelToken, record.Manifest.MountAt, publicBasePath, record.Manifest.Process);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            AbortStartedChild(child);
            throw FurionPluginOperationException.ProcessStartFailed(record.PluginId, ex.Message);
        }

        var committed = false;
        try
        {
            await FurionProcessTree.AssignChildAsync(child, entry, logger, cancellationToken).ConfigureAwait(false);

            lock (_entriesSync)
            {
                _entries[record.PluginId] = entry;
                TrackSlot(entry);
            }

            entry.BeginOutputCapture(process.OutputBytesLimit);
            StartExitWatch(entry);

            var healthy = await ProbeHealthyAsync(entry, process, ports, startupTimeoutSeconds, cancellationToken);
            if (!healthy)
            {
                var exited = child.HasExited;
                var exitCode = exited ? child.ExitCode : 0;
                await TerminateAndForgetAsync(record.PluginId, entry);
                if (exited)
                {
                    throw FurionPluginOperationException.ProcessStartFailed(record.PluginId, $"the process exited with code {exitCode} before becoming healthy.");
                }

                throw FurionPluginOperationException.ProcessUnhealthy(record.PluginId, startupTimeoutSeconds);
            }

            entry.EventBridge = AttachEventBridge(entry, process);
            entry.MarkCommitted();
            committed = true;
            FurionMetrics.ExternalProcessStarted.Add(1);
            logger.LogInformation("External plugin {PluginId} started (pid {ProcessId}, port {Port}).", record.PluginId, child.Id, ports.Values.FirstOrDefault());
        }
        finally
        {
            if (!committed)
            {
                await TerminateAndForgetAsync(record.PluginId, entry);
            }
        }
    }

    /// <summary>
    /// 启动失败后等待子进程退出上限，2 秒
    /// </summary>
    private const int StartedChildAbortWaitMilliseconds = 2000;

    /// <summary>
    /// 终止并释放启动失败的子进程
    /// </summary>
    /// <param name="child">已启动的子进程，为空时直接返回</param>
    private static void AbortStartedChild(Process? child)
    {
        if (child is null)
        {
            return;
        }

        try
        {
            if (!child.HasExited)
            {
                child.Kill(entireProcessTree: true);
                child.WaitForExit(StartedChildAbortWaitMilliseconds);
            }
        }
        catch (InvalidOperationException)
        {
        }
        finally
        {
            child.Dispose();
        }
    }

    /// <summary>
    /// 挂载事件桥订阅
    /// </summary>
    /// <remarks>
    /// 订阅按插件标识归属，插件禁用或卸载时成组移除。
    /// </remarks>
    /// <param name="entry">进程条目</param>
    /// <param name="process">进程声明</param>
    /// <returns>订阅句柄，未启用事件桥或缺依赖时为空</returns>
    internal IDisposable? AttachEventBridge(FurionExternalProcessEntry entry, FurionPluginProcess process)
    {
        if (process.Events.Count == 0 || eventBus is null)
        {
            return null;
        }

        var declared = process.Events.ToHashSet(StringComparer.Ordinal);
        var fullNamesOnly = declared.Any(static name => name.Contains('.', StringComparison.Ordinal));
        var subscription = eventBus.SubscribeAll((payload, _) =>
        {
            var type = payload.GetType();
            var simpleName = type.Name;
            var fullName = type.FullName ?? simpleName;
            var eventName = MatchEventName(declared, fullNamesOnly, simpleName, fullName);
            if (eventName is null)
            {
                return Task.CompletedTask;
            }

            if (!entry.TryEnqueueEvent(eventName, payload, tenant?.TenantId))
            {
                FurionMetrics.EventFailed.Add(1, new KeyValuePair<string, object?>("reason", "external_process_queue_full"));
                logger.LogWarning("Event bridge queue for {PluginId} is full; the event {EventName} is dropped.", entry.PluginId, eventName);
            }

            return Task.CompletedTask;
        }, entry.PluginId);
        entry.StartEventPump((reader, cancellationToken) => PumpEventsAsync(entry, reader, cancellationToken));
        return new EventBridgeHandle(subscription, entry);
    }

    /// <summary>
    /// 匹配事件声明名
    /// </summary>
    /// <remarks>
    /// 声明全名时只按全名匹配，同名事件按命名空间区分。
    /// 只声明简单名时按简单名匹配，通配符按全名投递。
    /// </remarks>
    /// <param name="declared">事件声明清单</param>
    /// <param name="fullNamesOnly">是否只声明了全名</param>
    /// <param name="simpleName">事件类型简单名</param>
    /// <param name="fullName">事件类型全名</param>
    /// <returns>命中的投递名，未命中为空</returns>
    private static string? MatchEventName(HashSet<string> declared, bool fullNamesOnly, string simpleName, string fullName)
    {
        if (declared.Contains("*") || declared.Contains(fullName))
        {
            return fullName;
        }

        return !fullNamesOnly && declared.Contains(simpleName) ? simpleName : null;
    }

    /// <summary>
    /// 串行消费事件桥队列
    /// </summary>
    /// <param name="entry">进程条目</param>
    /// <param name="reader">有界队列读取端</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task PumpEventsAsync(FurionExternalProcessEntry entry, ChannelReader<(string EventName, object Payload, string? TenantId)> reader, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var item in reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                await PushEventAsync(entry, item.EventName, item.Payload, item.TenantId, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Event bridge pump for {PluginId} stopped unexpectedly.", entry.PluginId);
        }
    }

    /// <summary>
    /// 推送事件到插件进程
    /// </summary>
    /// <remarks>
    /// 最多投递一次，失败不重发。
    /// </remarks>
    /// <param name="entry">进程条目</param>
    /// <param name="eventName">事件类型名</param>
    /// <param name="payload">事件负载</param>
    /// <param name="cancellationToken">取消令牌</param>
    internal Task PushEventAsync(FurionExternalProcessEntry entry, string eventName, object payload, CancellationToken cancellationToken)
        => PushEventAsync(entry, eventName, payload, null, cancellationToken);

    /// <summary>
    /// 推送事件到插件进程并标注租户
    /// </summary>
    /// <param name="entry">进程条目</param>
    /// <param name="eventName">事件类型名</param>
    /// <param name="payload">事件负载</param>
    /// <param name="tenantId">事件所属租户标识，空表示宿主域</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task PushEventAsync(FurionExternalProcessEntry entry, string eventName, object payload, string? tenantId, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(s_eventPushTimeout);
            var json = JsonSerializer.Serialize(new FurionEventBridgeEnvelope(eventName, payload, _timeProvider.GetUtcNow(), tenantId), FurionJsonSerializer.PlatformOptions);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            var eventPath = FurionExternalProcessPublicPath.Combine(entry.PublicBasePath, FurionPluginProcessDefaults.EventsPath);
            using var message = new HttpRequestMessage(HttpMethod.Post, FurionLoopbackAddress.Url(entry.Port, eventPath)) { Content = content };
            message.Headers.TryAddWithoutValidation(FurionDefaults.PluginChannelTokenHeader, entry.ChannelToken);
            using var response = await _httpClient.SendAsync(message, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Event bridge push for {PluginId} returned {StatusCode}; the event {EventName} is dropped.", entry.PluginId, (int)response.StatusCode, eventName);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Event bridge push for {PluginId} timed out after {TimeoutSeconds}s; the event {EventName} is dropped.", entry.PluginId, s_eventPushTimeout.TotalSeconds, eventName);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Event bridge push for {PluginId} failed; the event {EventName} is dropped.", entry.PluginId, eventName);
        }
    }

    /// <summary>
    /// 取声明限时与大脑上限的较小值
    /// </summary>
    /// <param name="declaredSeconds">插件清单声明的秒数</param>
    /// <param name="brainLimit">大脑配置的硬上限时长</param>
    /// <param name="timeoutKind">限时用途名</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>实际生效的秒数</returns>
    private int ApplyTimeoutLimit(int declaredSeconds, TimeSpan brainLimit, string timeoutKind, string pluginId)
    {
        var brainSeconds = ClampTimeoutSeconds(int.MaxValue, brainLimit);
        if (declaredSeconds > brainSeconds)
        {
            logger.LogWarning("External plugin {PluginId} declares a process {TimeoutKind} timeout of {DeclaredSeconds}s, above the brain limit of {BrainSeconds}s; the brain limit applies.", pluginId, timeoutKind, declaredSeconds, brainSeconds);
        }

        return ClampTimeoutSeconds(declaredSeconds, brainLimit);
    }

    /// <summary>
    /// 把声明秒数限制在大脑限时内
    /// </summary>
    /// <param name="declaredSeconds">声明秒数</param>
    /// <param name="brainLimit">大脑硬上限时长</param>
    /// <returns>不小于 1 秒且不超过上限的秒数</returns>
    internal static int ClampTimeoutSeconds(int declaredSeconds, TimeSpan brainLimit)
        => Math.Min(Math.Max(1, declaredSeconds), Math.Max(1, (int)Math.Ceiling(brainLimit.TotalSeconds)));

    /// <summary>
    /// 摘除事件桥订阅，失败不阻断停止
    /// </summary>
    /// <param name="entry">进程条目</param>
    private void DetachEventBridge(FurionExternalProcessEntry entry)
    {
        if (entry.EventBridge is not { } bridge)
        {
            return;
        }

        entry.EventBridge = null;
        try
        {
            entry.StopEventPump();
            bridge.Dispose();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to detach the event bridge of external plugin {PluginId}; continuing process shutdown.", entry.PluginId);
        }
    }

    /// <summary>
    /// 停止进程型插件
    /// </summary>
    /// <remarks>
    /// 超时终止整棵进程树，可重复调用。
    /// 进程仍未退出时条目保留在表内，直到观察到退出才移除并释放句柄。
    /// </remarks>
    /// <param name="record">插件记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task DeactivateAsync(FurionPluginRecord record, CancellationToken cancellationToken)
    {
        FurionExternalProcessEntry? entry;
        lock (_entriesSync)
        {
            _entries.TryGetValue(record.PluginId, out entry);
        }

        if (entry is null)
        {
            return;
        }

        DetachEventBridge(entry);
        var declaration = entry.Declaration ?? record.Manifest.Process;
        var shutdownTimeoutSeconds = ApplyTimeoutLimit(declaration?.ShutdownTimeoutSeconds ?? 10, options.PluginHost.ShutdownTimeout, "shutdown", record.PluginId);
        try
        {
            await entry.StopAsync(declaration, _httpClient, shutdownTimeoutSeconds, cancellationToken);
        }
        finally
        {
            if (entry.HasExitedSafely())
            {
                lock (_entriesSync)
                {
                    _entries.Remove(record.PluginId);
                    UntrackSlot(entry);
                }

                entry.Dispose();
            }
        }
    }

    /// <summary>
    /// 摘除已意外退出的进程条目
    /// </summary>
    /// <remarks>
    /// 可重复调用，条目不存在时直接返回。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    public void ForgetEntry(string pluginId)
    {
        FurionExternalProcessEntry? entry;
        lock (_entriesSync)
        {
            if (!_entries.Remove(pluginId, out entry))
            {
                return;
            }

            UntrackSlot(entry);
        }

        DetachEventBridge(entry);
        entry.Dispose();
    }

    /// <summary>
    /// 释放宿主持有的共享 HTTP 客户端
    /// </summary>
    /// <remarks>
    /// 不停止插件进程，停止用 <see cref="StopAllAsync" />。
    /// </remarks>
    public void Dispose() => _httpClient.Dispose();

    /// <summary>
    /// 停止全部进程型插件
    /// </summary>
    /// <remarks>
    /// 逐个停止，单个失败不阻断其余。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task StopAllAsync(CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _stopAllCalls);
        string[] pluginIds;
        lock (_entriesSync)
        {
            pluginIds = [.. _entries.Keys];
        }

        foreach (var pluginId in pluginIds)
        {
            var record = new FurionPluginRecord
            {
                PluginId = pluginId,
                Manifest = new FurionPluginManifest { Id = pluginId, Name = pluginId, Version = "0.0.0" },
                State = FurionPluginState.Enabled,
                InstallPath = string.Empty,
                InstalledAtUtc = _timeProvider.GetUtcNow()
            };
            try
            {
                await DeactivateAsync(record, CancellationToken.None);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Failed to stop external plugin {PluginId} during host shutdown.", record.PluginId);
            }
        }
    }

    /// <summary>
    /// 解析进程插件的公开路径前缀
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <returns>公开前缀，不需要前缀的挂载为空</returns>
    private string ResolvePublicBasePath(FurionPluginRecord record) => record.Manifest.MountAt switch
    {
        FurionPluginMountSlot.Root => string.Empty,
        FurionPluginMountSlot.Admin => options.RoutePrefix,
        FurionPluginMountSlot.Fixed => options.RoutePrefix + "/" + FurionDefaults.FixedProcessMountSegment + "/" + record.PluginId,
        FurionPluginMountSlot.Plugin when record.Manifest.Process?.PreservePath == true => options.RoutePrefix + "/" + record.PluginId,
        _ => string.Empty
    };

    /// <summary>
    /// 分配回环随机端口
    /// </summary>
    /// <param name="declarations">端口声明</param>
    /// <returns>按名分配的端口表</returns>
    private static Dictionary<string, int> AllocatePorts(IReadOnlyList<FurionPluginProcessPort> declarations)
    {
        var ports = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var declaration in declarations)
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Server.ExclusiveAddressUse = true;
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            ports[declaration.Name] = port;
        }

        return ports;
    }

    /// <summary>
    /// 允许继承给插件子进程的环境变量名
    /// </summary>
    /// <remarks>
    /// 只放行启动托管进程与定位运行时必需的变量，宿主连接串、密钥与云凭据不外泄。
    /// </remarks>
    private static readonly string[] s_inheritableEnvironmentVariables =
    [
        "PATH", "PATHEXT", "DOTNET_ROOT", "DOTNET_ROOT(x86)", "HOME", "USERPROFILE", "HOMEDRIVE", "HOMEPATH",
        "TEMP", "TMP", "TMPDIR", "LANG", "LC_ALL", "TZ", "SystemRoot", "windir", "ComSpec",
        "LD_LIBRARY_PATH", "DYLD_LIBRARY_PATH", "ASPNETCORE_ENVIRONMENT", "DOTNET_ENVIRONMENT",
        "DOTNET_CLI_TELEMETRY_OPTOUT", "DOTNET_NOLOGO", "DOTNET_SKIP_FIRST_TIME_EXPERIENCE"
    ];

    /// <summary>
    /// 探测健康直到就绪或超时
    /// </summary>
    /// <param name="entry">进程条目</param>
    /// <param name="process">进程声明</param>
    /// <param name="ports">端口表</param>
    /// <param name="startupTimeoutSeconds">健康就绪等待上限秒数，不超过大脑启动限时</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>是否健康就绪</returns>
    private async Task<bool> ProbeHealthyAsync(FurionExternalProcessEntry entry, FurionPluginProcess process, Dictionary<string, int> ports, int startupTimeoutSeconds, CancellationToken cancellationToken)
    {
        var health = process.Health ?? s_defaultHealth;
        var portName = health.Port;
        var port = ports.TryGetValue(portName, out var declared) ? declared : ports.Values.FirstOrDefault();
        var url = FurionLoopbackAddress.Url(port, FurionExternalProcessPublicPath.Combine(entry.PublicBasePath, health.Path));
        var intervalSeconds = Math.Max(1, health.IntervalSeconds);
        var deadline = _timeProvider.GetUtcNow().AddSeconds(startupTimeoutSeconds);

        var initialDelaySeconds = Math.Min(Math.Max(0, health.InitialDelaySeconds), startupTimeoutSeconds);
        if (initialDelaySeconds > 0)
        {
            await Task.Delay(TimeSpan.FromSeconds(initialDelaySeconds), _timeProvider, cancellationToken);
        }

        while (_timeProvider.GetUtcNow() < deadline)
        {
            var remaining = deadline - _timeProvider.GetUtcNow();
            if (remaining <= TimeSpan.Zero)
            {
                break;
            }

            try
            {
                var challenge = Base64.EncodeToString(RandomNumberGenerator.GetBytes(32));
                using var healthRequest = new HttpRequestMessage(HttpMethod.Get, url);
                healthRequest.Headers.TryAddWithoutValidation(FurionDefaults.PluginChannelChallengeHeader, challenge);
                using var probeTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                probeTimeout.CancelAfter(TimeSpan.FromSeconds(Math.Min(intervalSeconds, Math.Max(0.5, remaining.TotalSeconds))));
                using var response = await _httpClient.SendAsync(healthRequest, probeTimeout.Token);
                if ((int)response.StatusCode is >= 200 and <= 399)
                {
                    return VerifiesChallenge(response, entry.ChannelToken, challenge);
                }
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogDebug("Health probe for external plugin {PluginId} timed out after {IntervalSeconds}s.", entry.PluginId, intervalSeconds);
                if (entry.HasExitedSafely())
                {
                    return false;
                }
            }
            catch (Exception exception)
            {
                logger.LogDebug(exception, "Health probe for external plugin {PluginId} failed; retrying within the startup window.", entry.PluginId);
                if (entry.HasExitedSafely())
                {
                    return false;
                }
            }

            var remainingSeconds = Math.Max(0, (deadline - _timeProvider.GetUtcNow()).TotalSeconds);
            await Task.Delay(TimeSpan.FromSeconds(Math.Min(intervalSeconds, remainingSeconds)), _timeProvider, cancellationToken);
        }

        return false;
    }

    /// <summary>
    /// 判断健康回执是否证明子进程持有通道令牌
    /// </summary>
    /// <remarks>
    /// 回执为令牌与挑战的 HMAC-SHA256 Base64，令牌不出现在请求里。
    /// </remarks>
    /// <param name="response">健康回执</param>
    /// <param name="token">本条目的通道令牌</param>
    /// <param name="challenge">本次随机挑战</param>
    /// <returns>回执证明持有令牌时为真</returns>
    internal static bool VerifiesChallenge(HttpResponseMessage response, string token, string challenge)
    {
        if (!response.Headers.TryGetValues(FurionDefaults.PluginChannelChallengeResponseHeader, out var values))
        {
            return false;
        }

        var expected = ComputeChallengeResponse(token, challenge);
        foreach (var value in values)
        {
            if (CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(value), Encoding.UTF8.GetBytes(expected)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 计算健康挑战回执
    /// </summary>
    /// <param name="token">通道令牌</param>
    /// <param name="challenge">随机挑战</param>
    /// <returns>HMAC-SHA256 的 Base64 回执</returns>
    internal static string ComputeChallengeResponse(string token, string challenge)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(token));
        return Base64.EncodeToString(hmac.ComputeHash(Encoding.UTF8.GetBytes(challenge)));
    }

    /// <summary>
    /// 启动进程退出观察
    /// </summary>
    /// <param name="entry">进程条目</param>
    private void StartExitWatch(FurionExternalProcessEntry entry)
    {
        using (ExecutionContext.SuppressFlow())
        {
            FurionBackgroundTask.Observe(WatchExitAsync(entry), logger, "process-exit-watch", entry.PluginId);
        }
    }

    /// <summary>
    /// 观察进程退出并回调
    /// </summary>
    /// <param name="entry">进程条目</param>
    private async Task WatchExitAsync(FurionExternalProcessEntry entry)
    {
        ProcessExitStatus status;
        try
        {
            status = await entry.Process.WaitForExitStatusAsync(entry.ExitWatchToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (InvalidOperationException)
        {
            return;
        }

        if (status.Signal is { } signal)
        {
            logger.LogInformation("External plugin {PluginId} exited after signal {Signal} with code {ExitCode}.", entry.PluginId, signal, status.ExitCode);
        }

        var exitCode = status.ExitCode;
        if (entry.Stopping || !entry.Committed)
        {
            return;
        }

        try
        {
            await entry.KillTreeAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Failed to reap the process tree of externally exited plugin {PluginId}.", entry.PluginId);
        }

        lock (_entriesSync)
        {
            if (_entries.TryGetValue(entry.PluginId, out var current) && ReferenceEquals(current, entry))
            {
                _entries.Remove(entry.PluginId);
                UntrackSlot(entry);
            }
        }

        entry.Dispose();

        var handler = UnexpectedExitHandler;
        if (handler is null)
        {
            return;
        }

        try
        {
            await handler(entry.PluginId, exitCode);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Unexpected-exit handling for plugin {PluginId} failed.", entry.PluginId);
        }
    }

    /// <summary>
    /// 整树终止并移除条目
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="entry">进程条目</param>
    private async Task TerminateAndForgetAsync(string pluginId, FurionExternalProcessEntry entry)
    {
        DetachEventBridge(entry);
        await entry.KillTreeAsync();
        lock (_entriesSync)
        {
            _entries.Remove(pluginId);
            UntrackSlot(entry);
        }

        entry.Dispose();
    }

    /// <summary>
    /// 事件桥句柄，释放订阅时停止消费
    /// </summary>
    /// <param name="subscription">事件总线订阅句柄</param>
    /// <param name="entry">进程条目</param>
    private sealed class EventBridgeHandle(IDisposable subscription, FurionExternalProcessEntry entry) : IDisposable
    {
        /// <summary>
        /// 是否已释放
        /// </summary>
        private bool _disposed;

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            entry.StopEventPump();
            subscription.Dispose();
        }
    }
}
