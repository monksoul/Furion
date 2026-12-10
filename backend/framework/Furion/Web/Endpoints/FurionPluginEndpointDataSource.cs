// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;

namespace Furion.Web.Endpoints;

/// <summary>
/// 保存插件运行期注册端点的数据源
/// </summary>
/// <remarks>
/// 插件运行期注册的 Minimal API 端点都加入本数据源。
/// 端点变化后新注册立刻可用，卸载立刻消失。
/// 端点按插件标识归属，停用插件时成组删除。
/// </remarks>
/// <param name="authorizationOptions">宿主授权选项，空表示不校验策略可达性</param>
/// <param name="options">大脑配置，空时不附加原生请求限时</param>
internal sealed class FurionPluginEndpointDataSource(
    IOptions<AuthorizationOptions>? authorizationOptions = null,
    IOptions<FurionOptions>? options = null) : EndpointDataSource, IDisposable
{
    /// <summary>
    /// 大脑配置，空时不附加原生请求限时
    /// </summary>
    private readonly FurionOptions? _options = options?.Value;

    /// <summary>
    /// 端点清单
    /// </summary>
    private readonly List<RouteEndpoint> _endpoints = [];

    /// <summary>
    /// 按插件标识索引的端点
    /// </summary>
    private readonly Dictionary<string, List<RouteEndpoint>> _endpointsByPlugin = new(StringComparer.Ordinal);

    /// <summary>
    /// 根槽端点按路由模板分组
    /// </summary>
    private readonly Dictionary<string, List<RouteEndpoint>> _rootEndpoints = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 插件单次调用限时的上限
    /// </summary>
    private TimeSpan MaxInvocationTimeout => _options is null
        ? TimeSpan.MaxValue
        : FurionPluginInvocationTimeouts.Scale(_options.PluginCall.InvocationTimeout, FurionPluginInvocationTimeouts.Multiplier);

    /// <summary>
    /// 端点清单读写锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 端点只读快照，空表示有变更待重建
    /// </summary>
    private Endpoint[]? _snapshot;

    /// <summary>
    /// 宿主端点数据源集合，未装配时为空
    /// </summary>
    private ICollection<EndpointDataSource>? _hostSources;

    /// <summary>
    /// 登记宿主端点数据源集合
    /// </summary>
    /// <remarks>
    /// 登记后新增的宿主端点同样参与根槽查重。
    /// </remarks>
    /// <param name="sources">宿主端点数据源集合</param>
    /// <exception cref="ArgumentNullException">宿主端点数据源集合为空时抛出</exception>
    public void AttachHostDataSources(ICollection<EndpointDataSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        _hostSources = sources;
    }

    /// <summary>
    /// 变更令牌源
    /// </summary>
    private readonly FurionRefreshableChangeToken _tokens = new();

    /// <inheritdoc />
    public override IReadOnlyList<Endpoint> Endpoints
    {
        get
        {
            if (Volatile.Read(ref _snapshot) is { } snapshot)
            {
                return snapshot;
            }

            lock (_sync)
            {
                return Volatile.Read(ref _snapshot) ?? RebuildSnapshot();
            }
        }
    }

    /// <summary>
    /// 失效端点只读快照
    /// </summary>
    internal void InvalidateSnapshot()
    {
        lock (_sync)
        {
            Volatile.Write(ref _snapshot, null);
        }
    }

    /// <summary>
    /// 重建端点只读快照
    /// </summary>
    /// <remarks>
    /// 调用方必须持有端点清单锁。
    /// </remarks>
    /// <returns>重建后的快照</returns>
    private Endpoint[] RebuildSnapshot()
    {
        var snapshot = _endpoints.ToArray();
        Volatile.Write(ref _snapshot, snapshot);
        return snapshot;
    }

    /// <inheritdoc />
    public override IChangeToken GetChangeToken() => _tokens.GetChangeToken();

    /// <summary>
    /// 加入插件端点
    /// </summary>
    /// <param name="endpoint">端点</param>
    /// <exception cref="ArgumentNullException">端点为空时抛出</exception>
    /// <exception cref="FurionPluginEndpointTimeoutException">限时非正、超过上限或不允许关闭时抛出</exception>
    /// <exception cref="FurionPluginRouteMappingException">与已登记根槽端点或宿主端点冲突时抛出</exception>
    /// <exception cref="FurionPluginOperationException">端点声明的授权策略在宿主侧不可达时抛出</exception>
    public void Add(RouteEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        endpoint = ApplyNativeTimeout(endpoint);
        lock (_sync)
        {
            EnsureNoReservedPathConflict(endpoint);
            EnsureRootRouteUnique(endpoint);
            EnsureNoHostRouteConflict(endpoint);
            EnsureAuthorizationPoliciesReachable(endpoint);
            _endpoints.Add(endpoint);
            TrackPluginEndpoint(endpoint);
            TrackRoot(endpoint);
            Volatile.Write(ref _snapshot, null);
        }

        Notify();
    }

    /// <summary>
    /// 关闭插件端点的原生请求限时
    /// </summary>
    /// <remarks>
    /// 插件端点由看门狗限时。
    /// </remarks>
    /// <param name="endpoint">待登记端点</param>
    /// <returns>带原生限时关闭元数据的端点，未注入配置时原样返回</returns>
    private RouteEndpoint ApplyNativeTimeout(RouteEndpoint endpoint)
    {
        if (_options is null)
        {
            return endpoint;
        }

        var invocation = endpoint.Metadata.GetMetadata<FurionPluginInvocationMetadataAttribute>();
        if (invocation is not null)
        {
            ValidateInvocationMetadata(endpoint, invocation);
        }

        return WithMetadata(endpoint, new DisableRequestTimeoutAttribute());
    }

    /// <summary>
    /// 追加端点元数据
    /// </summary>
    /// <param name="endpoint">原端点</param>
    /// <param name="metadata">追加的元数据</param>
    /// <returns>新端点</returns>
    private static RouteEndpoint WithMetadata(RouteEndpoint endpoint, object metadata) => new(
        endpoint.RequestDelegate!,
        endpoint.RoutePattern,
        endpoint.Order,
        new EndpointMetadataCollection(endpoint.Metadata.Append(metadata)),
        endpoint.DisplayName);

    /// <summary>
    /// 校验插件端点的调用限时元数据
    /// </summary>
    /// <remarks>
    /// 插件只能在上限内放宽限时。
    /// 只有框架识别的流式与长连接端点允许关闭限时。
    /// </remarks>
    /// <param name="endpoint">待登记端点</param>
    /// <param name="invocation">端点声明的调用限时元数据</param>
    /// <exception cref="FurionPluginEndpointTimeoutException">限时非正、超过上限或不允许关闭时抛出</exception>
    private void ValidateInvocationMetadata(RouteEndpoint endpoint, FurionPluginInvocationMetadataAttribute invocation)
    {
        var frameworkLongRunning = endpoint.Metadata.GetMetadata<HubMetadata>() is not null
            || FurionEventStreamEndpoint.DeclaresEventStream(endpoint);
        if (invocation.DisableTimeout && !frameworkLongRunning)
        {
            throw new FurionPluginEndpointTimeoutException(
                "Plugin endpoints cannot disable the invocation timeout; only framework-recognized streaming or long-running endpoints may opt out.");
        }

        if (invocation.Timeout is not { } timeout)
        {
            return;
        }

        if (timeout <= TimeSpan.Zero)
        {
            throw new FurionPluginEndpointTimeoutException($"The plugin invocation timeout must be positive; got {timeout}.");
        }

        if (timeout > MaxInvocationTimeout)
        {
            throw new FurionPluginEndpointTimeoutException($"The plugin invocation timeout {timeout} exceeds the maximum allowed {MaxInvocationTimeout}.");
        }
    }

    /// <summary>
    /// 校验端点声明的授权策略在宿主侧可达
    /// </summary>
    /// <remarks>
    /// 宿主授权中间件只认宿主容器里的策略。
    /// 插件自己注册的策略登记时失败，应改用权限短码。
    /// </remarks>
    /// <param name="endpoint">待加入端点</param>
    /// <exception cref="FurionPluginOperationException">策略未在宿主侧注册时抛出</exception>
    private void EnsureAuthorizationPoliciesReachable(RouteEndpoint endpoint)
    {
        var options = authorizationOptions?.Value;
        if (options is null)
        {
            return;
        }

        var pluginId = endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>()?.PluginId ??
                       FurionDefaults.BrainId;
        foreach (var authorize in endpoint.Metadata.OfType<AuthorizeAttribute>())
        {
            var policy = authorize.Policy;
            if (string.IsNullOrEmpty(policy)
                || string.Equals(policy, FurionDefaults.FurionPolicyName, StringComparison.Ordinal)
                || options.GetPolicy(policy) is not null)
            {
                continue;
            }

            throw FurionPluginOperationException.ActivationFailed(
                pluginId,
                "endpoints",
                $"authorization policy '{policy}'",
                new InvalidOperationException(
                    $"Plugin '{pluginId}' declares the authorization policy '{policy}', which is registered in the plugin's own container and is not reachable from the host authorization middleware. Register the policy on the host, or declare 'permission' with a business short code and let the brain compose the full code."));
        }
    }

    /// <summary>
    /// 校验根槽端点路由在宿主根唯一
    /// </summary>
    /// <remarks>
    /// 根槽端点没有插件标识段，同方法同模板只能登记一个。
    /// <c>about</c>、<c>/about</c> 与 <c>/about/</c> 视为同一条路由。
    /// 非根槽端点按插件前缀隔离，不参与本校验。
    /// </remarks>
    /// <param name="endpoint">待加入端点</param>
    /// <exception cref="FurionPluginRouteMappingException">根槽端点与已登记根槽端点冲突时抛出</exception>
    private void EnsureRootRouteUnique(RouteEndpoint endpoint)
    {
        if (endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is not { Mount: FurionPluginMountSlot.Root })
        {
            return;
        }

        var pattern = NormalizeTemplate(endpoint.RoutePattern.RawText);
        if (!_rootEndpoints.TryGetValue(pattern, out var existingEndpoints))
        {
            return;
        }

        var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods;
        var effectiveMethods = methods is { Count: > 0 }
            ? methods.Select(static string? (method) => method)
            : [null];
        foreach (var method in effectiveMethods)
        {
            var conflict = existingEndpoints.Any(existing =>
                MethodsOverlap(method, existing.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods));
            if (!conflict)
            {
                continue;
            }

            var label = method ?? "ANY";
            throw new FurionPluginRouteMappingException(
                $"Root-slot endpoint '{label} {pattern}' is already registered at the host root; root-slot plugins must not map the same route.");
        }
    }

    /// <summary>
    /// 校验根槽端点没有占用平台保留路径
    /// </summary>
    /// <remarks>
    /// 根槽端点不能占用平台保留路径。
    /// </remarks>
    /// <param name="endpoint">待加入端点</param>
    /// <exception cref="FurionPluginRouteMappingException">根槽端点落在平台保留前缀内时抛出</exception>
    private void EnsureNoReservedPathConflict(RouteEndpoint endpoint)
    {
        if (endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is not { Mount: FurionPluginMountSlot.Root } metadata)
        {
            return;
        }

        var template = NormalizeTemplate(endpoint.RoutePattern.RawText);
        if (template.Length == 0)
        {
            return;
        }

        if (FurionReservedPathPolicy.IsPlatformPath(template, metadata.RoutePrefix))
        {
            throw new FurionPluginRouteMappingException($"The root slot endpoint route '{template}' falls under a platform reserved path prefix; keep '{metadata.RoutePrefix.TrimEnd('/')}' and '{FurionDefaults.ApiRoutePrefix.TrimEnd('/')}' paths for the host.");
        }
    }

    /// <summary>
    /// 校验端点与宿主端点是否重复
    /// </summary>
    /// <remarks>
    /// 宿主端点包括控制器、Razor Pages 与 Minimal API。
    /// 普通插件槽端点只与同一插件的宿主端点比对。
    /// 未登记宿主数据源时跳过，数据源枚举失败同样跳过。
    /// </remarks>
    /// <param name="endpoint">待加入端点</param>
    /// <exception cref="FurionPluginRouteMappingException">与宿主已有端点冲突时抛出</exception>
    private void EnsureNoHostRouteConflict(RouteEndpoint endpoint)
    {
        if (_hostSources is null
            || endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is not { } metadata)
        {
            return;
        }

        var privileged = metadata.Mount is FurionPluginMountSlot.Root or FurionPluginMountSlot.Admin;
        var pluginScoped = metadata.Mount is FurionPluginMountSlot.Plugin;
        if (!privileged && !pluginScoped)
        {
            return;
        }

        var template = NormalizeTemplate(endpoint.RoutePattern.RawText);
        foreach (var source in _hostSources)
        {
            if (ReferenceEquals(source, this))
            {
                continue;
            }

            IReadOnlyList<Endpoint> hostEndpoints;
            try
            {
                hostEndpoints = source.Endpoints;
            }
            catch (Exception)
            {
                continue;
            }

            foreach (var hostEndpoint in hostEndpoints)
            {
                if (hostEndpoint is not RouteEndpoint routeEndpoint ||
                    NormalizeTemplate(routeEndpoint.RoutePattern.RawText) != template)
                {
                    continue;
                }

                if (pluginScoped
                    && (routeEndpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is not { } hostMetadata
                        || !string.Equals(hostMetadata.PluginId, metadata.PluginId, StringComparison.Ordinal)))
                {
                    continue;
                }

                if (!MethodsConflict(endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods,
                        routeEndpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods))
                {
                    continue;
                }

                if (pluginScoped)
                {
                    throw new FurionPluginRouteMappingException(
                        $"Plugin '{metadata.PluginId}' endpoint '{endpoint.RoutePattern.RawText}' conflicts with a controller or minimal API endpoint '{routeEndpoint.RoutePattern.RawText}' in the same plugin; declare one route per method.");
                }

                throw new FurionPluginRouteMappingException(
                    $"{metadata.Mount}-slot endpoint '{endpoint.RoutePattern.RawText}' conflicts with an existing host endpoint '{routeEndpoint.RoutePattern.RawText}'; privileged-slot plugins must not map a route already served by the host.");
            }
        }
    }

    /// <summary>
    /// 判断两个端点的方法集合是否相交
    /// </summary>
    /// <remarks>
    /// 任一端点没有方法约束时与任何方法相交。
    /// </remarks>
    /// <param name="left">新端点方法集合，空表示任意谓词</param>
    /// <param name="right">已有端点方法集合，空表示任意谓词</param>
    /// <returns>相交返回真</returns>
    private static bool MethodsConflict(IReadOnlyList<string>? left, IReadOnlyList<string>? right)
    {
        if (left is not { Count: > 0 } || right is not { Count: > 0 })
        {
            return true;
        }

        return left.Any(method => right.Contains(method, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 把路由模板归一成可比较的形状
    /// </summary>
    /// <remarks>
    /// 去掉首尾斜杠，忽略大小写，参数段只保留花括号，{id} 与 {name} 视为同一形状。
    /// </remarks>
    /// <param name="template">路由模板原文</param>
    /// <returns>归一后的模板</returns>
    private static string NormalizeTemplate(string? template) => FurionRouteTemplateNormalizer.Normalize(template);

    /// <summary>
    /// 判断单方法是否与端点方法集合相交
    /// </summary>
    /// <param name="method">新端点方法，空表示任意谓词</param>
    /// <param name="existingMethods">已登记端点的方法集合，空表示任意谓词</param>
    /// <returns>相交返回真</returns>
    private static bool MethodsOverlap(string? method, IReadOnlyList<string>? existingMethods)
    {
        if (method is null || existingMethods is null || existingMethods.Count == 0)
        {
            return true;
        }

        return existingMethods.Contains(method, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 移除单条插件端点
    /// </summary>
    /// <param name="endpoint">端点</param>
    /// <returns>是否实际移除</returns>
    /// <exception cref="ArgumentNullException">端点为空时抛出</exception>
    public bool Remove(RouteEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        bool removed;
        lock (_sync)
        {
            removed = _endpoints.Remove(endpoint);
            if (removed)
            {
                UntrackPluginEndpoint(endpoint);
                UntrackRoot(endpoint);
                Volatile.Write(ref _snapshot, null);
            }
        }

        if (removed)
        {
            Notify();
        }

        return removed;
    }

    /// <summary>
    /// 移除插件的全部端点
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>是否实际移除</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public bool RemovePlugin(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        int removed;
        lock (_sync)
        {
            _endpointsByPlugin.Remove(pluginId, out var endpoints);
            removed = 0;
            if (endpoints is not null)
            {
                foreach (var endpoint in endpoints)
                {
                    if (_endpoints.Remove(endpoint))
                    {
                        removed++;
                    }
                }
            }

            removed += _endpoints.RemoveAll(endpoint =>
                string.Equals(endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>()?.PluginId, pluginId, StringComparison.Ordinal));

            if (removed > 0)
            {
                if (_rootEndpoints.Count > 0)
                {
                    RebuildRootIndex();
                }

                Volatile.Write(ref _snapshot, null);
            }
        }

        if (removed > 0)
        {
            Notify();
        }

        return removed > 0;
    }

    /// <summary>
    /// 统计指定插件仍登记的端点数
    /// </summary>
    /// <remarks>
    /// 卸载并注销登记后应为零，供卸载残留诊断读取。
    /// 端点无法归属到程序集时按命中计。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="assemblyFilter">程序集归属谓词，只统计命中的端点，空表示不过滤</param>
    /// <returns>仍登记的端点数</returns>
    internal int CountPlugin(string pluginId, Func<Assembly, bool>? assemblyFilter = null)
    {
        lock (_sync)
        {
            return _endpoints.Count(endpoint =>
                string.Equals(endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>()?.PluginId, pluginId,
                    StringComparison.Ordinal)
                && (assemblyFilter is null || EndpointAssembly(endpoint) is not { } assembly ||
                    assemblyFilter(assembly)));
        }
    }

    /// <summary>
    /// 取端点处理器所属程序集
    /// </summary>
    /// <param name="endpoint">端点</param>
    /// <returns>处理器所属程序集，取不到时为空</returns>
    private static Assembly? EndpointAssembly(Endpoint endpoint) =>
        endpoint.RequestDelegate?.Method.DeclaringType?.Assembly;

    /// <summary>
    /// 查询是否已登记同方法同模板的端点
    /// </summary>
    /// <remarks>
    /// 方法与路由模板均忽略大小写。
    /// 方法为空表示匹配任意谓词，同模板即命中。
    /// 专供根前端控制器与已登记端点查重。
    /// </remarks>
    /// <param name="method">HTTP 方法，空表示匹配任意谓词</param>
    /// <param name="pattern">完整路由模板</param>
    /// <returns>是否已存在同方法同模板的端点</returns>
    /// <exception cref="ArgumentNullException">路由模板为空时抛出</exception>
    /// <exception cref="ArgumentException">路由模板为空或只含空白时抛出</exception>
    internal bool HasEndpoint(string? method, string pattern)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pattern);
        var anyMethod = string.IsNullOrWhiteSpace(method);
        var upperMethod = anyMethod ? null : method!.ToUpperInvariant();
        lock (_sync)
        {
            var normalized = NormalizeTemplate(pattern);
            return _endpoints.Exists(endpoint =>
                string.Equals(NormalizeTemplate(endpoint.RoutePattern.RawText), normalized,
                    StringComparison.OrdinalIgnoreCase)
                && (anyMethod || endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods
                        .Any(candidate => string.Equals(candidate, upperMethod, StringComparison.OrdinalIgnoreCase)) ==
                    true));
        }
    }

    /// <summary>
    /// 替换已注册端点
    /// </summary>
    /// <remarks>
    /// 被替换端点不在清单里时不做替换。
    /// </remarks>
    /// <param name="previous">被替换端点</param>
    /// <param name="endpoint">新端点</param>
    /// <exception cref="FurionPluginRouteMappingException">新端点与已登记根槽端点或宿主端点冲突时抛出</exception>
    /// <exception cref="FurionPluginOperationException">新端点声明的授权策略在宿主侧不可达时抛出</exception>
    public void Replace(RouteEndpoint previous, RouteEndpoint endpoint)
    {
        bool replaced;
        lock (_sync)
        {
            var index = _endpoints.IndexOf(previous);
            if (index < 0)
            {
                return;
            }

            UntrackRoot(previous);
            UntrackPluginEndpoint(previous);
            try
            {
                EnsureNoReservedPathConflict(endpoint);
                EnsureRootRouteUnique(endpoint);
                EnsureNoHostRouteConflict(endpoint);
                EnsureAuthorizationPoliciesReachable(endpoint);
            }
            catch
            {
                TrackRoot(previous);
                TrackPluginEndpoint(previous);
                throw;
            }

            _endpoints[index] = endpoint;
            TrackRoot(endpoint);
            TrackPluginEndpoint(endpoint);
            Volatile.Write(ref _snapshot, null);
            replaced = true;
        }

        if (replaced)
        {
            Notify();
        }
    }

    /// <summary>
    /// 按插件标识登记端点
    /// </summary>
    /// <param name="endpoint">插件端点</param>
    private void TrackPluginEndpoint(RouteEndpoint endpoint)
    {
        var pluginId = endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>()?.PluginId;
        if (string.IsNullOrWhiteSpace(pluginId))
        {
            return;
        }

        if (!_endpointsByPlugin.TryGetValue(pluginId, out var endpoints))
        {
            endpoints = [];
            _endpointsByPlugin[pluginId] = endpoints;
        }

        endpoints.Add(endpoint);
    }

    /// <summary>
    /// 按插件标识注销端点
    /// </summary>
    /// <param name="endpoint">插件端点</param>
    private void UntrackPluginEndpoint(RouteEndpoint endpoint)
    {
        var pluginId = endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>()?.PluginId;
        if (string.IsNullOrWhiteSpace(pluginId) || !_endpointsByPlugin.TryGetValue(pluginId, out var endpoints))
        {
            return;
        }

        endpoints.Remove(endpoint);
        if (endpoints.Count == 0)
        {
            _endpointsByPlugin.Remove(pluginId);
        }
    }

    /// <summary>
    /// 记录根槽端点
    /// </summary>
    /// <param name="endpoint">端点</param>
    private void TrackRoot(RouteEndpoint endpoint)
    {
        if (endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>() is not { Mount: FurionPluginMountSlot.Root })
        {
            return;
        }

        var pattern = NormalizeTemplate(endpoint.RoutePattern.RawText);
        if (!_rootEndpoints.TryGetValue(pattern, out var endpoints))
        {
            endpoints = [];
            _rootEndpoints[pattern] = endpoints;
        }

        endpoints.Add(endpoint);
    }

    /// <summary>
    /// 移除根槽端点索引
    /// </summary>
    /// <param name="endpoint">端点</param>
    private void UntrackRoot(RouteEndpoint endpoint)
    {
        var pattern = NormalizeTemplate(endpoint.RoutePattern.RawText);
        if (!_rootEndpoints.TryGetValue(pattern, out var endpoints))
        {
            return;
        }

        endpoints.Remove(endpoint);
        if (endpoints.Count == 0)
        {
            _rootEndpoints.Remove(pattern);
        }
    }

    /// <summary>
    /// 按当前端点清单重建根槽索引
    /// </summary>
    private void RebuildRootIndex()
    {
        _rootEndpoints.Clear();
        foreach (var endpoint in _endpoints)
        {
            TrackRoot(endpoint);
        }
    }

    /// <summary>
    /// 触发路由系统重建端点表
    /// </summary>
    private void Notify() => _tokens.Notify();

    /// <summary>
    /// 释放变更信号源
    /// </summary>
    public void Dispose() => _tokens.Dispose();
}
