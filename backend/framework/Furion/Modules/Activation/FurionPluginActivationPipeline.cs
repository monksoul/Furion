// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;

namespace Furion.Modules.Activation;

/// <summary>
/// 插件模块在应用期使用的装配管道
/// </summary>
/// <remarks>
/// <c>MapGet</c>、<c>Use</c>、<c>UseMiddleware</c> 写法与宿主相同。
/// 端点自动加上插件前缀和归属信息。
/// 中间件只在这个插件的前缀下运行，不影响宿主和其他插件。
/// </remarks>
internal sealed class FurionPluginActivationPipeline : IFurionModulePipeline
{
    /// <summary>
    /// 归属插件标识
    /// </summary>
    private readonly string _pluginId;

    /// <summary>
    /// 端点挂载槽位
    /// </summary>
    private readonly FurionPluginMountSlot _mount;

    /// <summary>
    /// 统一路由前缀
    /// </summary>
    private readonly string _routePrefix;

    /// <summary>
    /// 插件服务提供器
    /// </summary>
    private readonly IServiceProvider _pluginServices;

    /// <summary>
    /// 可变端点表
    /// </summary>
    private readonly FurionPluginEndpointDataSource _endpointSource;

    /// <summary>
    /// 插件中间件前缀登记表
    /// </summary>
    private readonly FurionPluginPipelineTable _table;

    /// <summary>
    /// 宿主服务器特性
    /// </summary>
    private readonly IFeatureCollection _serverFeatures;

    /// <summary>
    /// 插件注册的中间件组件
    /// </summary>
    private readonly List<Func<RequestDelegate, RequestDelegate>> _components = [];

    /// <summary>
    /// 内部端点路由构建器
    /// </summary>
    private readonly InnerRouteBuilder _inner;

    /// <summary>
    /// 前缀路由组，根前端槽为空
    /// </summary>
    private readonly RouteGroupBuilder? _group;

    /// <summary>
    /// 初始化插件激活管道
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="mount">端点挂载槽位</param>
    /// <param name="pluginServices">插件服务提供器</param>
    /// <param name="endpointSource">可变端点表</param>
    /// <param name="table">插件中间件前缀登记表</param>
    /// <param name="serverFeatures">宿主服务器特性</param>
    /// <param name="routePrefix">统一路由前缀，默认 /furion</param>
    /// <exception cref="ArgumentNullException">插件标识、服务提供器、端点表或登记表为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public FurionPluginActivationPipeline(
        string pluginId,
        FurionPluginMountSlot mount,
        IServiceProvider pluginServices,
        FurionPluginEndpointDataSource endpointSource,
        FurionPluginPipelineTable table,
        IFeatureCollection serverFeatures,
        string routePrefix = FurionDefaults.RoutePrefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(pluginServices);
        ArgumentNullException.ThrowIfNull(endpointSource);
        ArgumentNullException.ThrowIfNull(table);
        _pluginId = pluginId;
        _mount = mount;
        _routePrefix = routePrefix;
        _pluginServices = pluginServices;
        _endpointSource = endpointSource;
        _table = table;
        _serverFeatures = serverFeatures;
        ApplicationServices = pluginServices;

        _inner = new InnerRouteBuilder(pluginServices);
        var prefixBody = mount.GetPrefixBody(pluginId, _routePrefix);
        if (!string.IsNullOrEmpty(prefixBody))
        {
            _group = _inner.MapGroup("/" + prefixBody);
        }
    }

    /// <inheritdoc />
    public IServiceProvider Services => _pluginServices;

    /// <inheritdoc />
    public IServiceProvider ApplicationServices { get; set; }

    /// <inheritdoc />
    public IFeatureCollection ServerFeatures => _serverFeatures;

    /// <inheritdoc />
    public IDictionary<string, object?> Properties { get; } = new Dictionary<string, object?>();

    /// <inheritdoc />
    public ICollection<EndpointDataSource> DataSources => _group is null ? _inner.DataSources : ((IEndpointRouteBuilder)_group).DataSources;

    /// <inheritdoc />
    IServiceProvider IEndpointRouteBuilder.ServiceProvider => _pluginServices;

    /// <inheritdoc />
    IApplicationBuilder IEndpointRouteBuilder.CreateApplicationBuilder() => new ApplicationBuilder(_pluginServices);

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">中间件为空时抛出</exception>
    public IApplicationBuilder Use(Func<RequestDelegate, RequestDelegate> middleware)
    {
        ArgumentNullException.ThrowIfNull(middleware);
        _components.Add(middleware);
        return this;
    }

    /// <inheritdoc />
    public IApplicationBuilder New() => new ApplicationBuilder(_pluginServices);

    /// <inheritdoc />
    public RequestDelegate Build()
    {
        RequestDelegate pipeline = static context =>
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return Task.CompletedTask;
        };

        for (var index = _components.Count - 1; index >= 0; index--)
        {
            pipeline = _components[index](pipeline);
        }

        return pipeline;
    }

    /// <summary>
    /// 提交端点和中间件
    /// </summary>
    /// <remarks>
    /// 全部模块装配完后调用一次。
    /// </remarks>
    public void Attach()
    {
        foreach (var source in _inner.DataSources)
        {
            foreach (var endpoint in source.Endpoints)
            {
                if (endpoint is RouteEndpoint route)
                {
                    Forward(route);
                }
            }
        }

        _table.Set(_pluginId, _mount, _routePrefix, _components);
    }

    /// <summary>
    /// 把端点加上归属信息后送进可变端点表
    /// </summary>
    /// <param name="original">待转发的端点</param>
    private void Forward(RouteEndpoint original)
    {
        var builder = new RouteEndpointBuilder(original.RequestDelegate, original.RoutePattern, original.Order)
        {
            DisplayName = original.DisplayName
        };
        foreach (var metadata in original.Metadata)
        {
            builder.Metadata.Add(metadata);
        }

        var requireAuthorization = _pluginServices.GetService<FurionOptions>()?.Security.RequirePluginAuthorization ?? false;
        var (permission, anonymous) = FurionPluginEndpointAuthorization.Normalize(builder.Metadata, _pluginId, requireAuthorization);
        builder.Metadata.Add(new FurionPluginEndpointMetadata(_pluginId, permission, anonymous, Mount: _mount, RoutePrefix: _routePrefix));
        _endpointSource.Add((RouteEndpoint)builder.Build());
    }

    /// <summary>
    /// 临时保存插件端点的路由构建器
    /// </summary>
    /// <param name="serviceProvider">插件服务提供器</param>
    private sealed class InnerRouteBuilder(IServiceProvider serviceProvider) : IEndpointRouteBuilder
    {
        /// <inheritdoc />
        public IServiceProvider ServiceProvider { get; } = serviceProvider;

        /// <inheritdoc />
        public ICollection<EndpointDataSource> DataSources { get; } = new List<EndpointDataSource>();

        /// <inheritdoc />
        public IApplicationBuilder CreateApplicationBuilder() => new ApplicationBuilder(ServiceProvider);
    }
}
