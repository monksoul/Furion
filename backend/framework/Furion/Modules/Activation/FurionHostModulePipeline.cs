// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;

namespace Furion.Modules.Activation;

/// <summary>
/// 宿主与平台模块使用的原生装配管道
/// </summary>
/// <remarks>
/// 中间件、端点与服务都取自宿主管道，与直接用 <see cref="WebApplication" /> 相同。
/// </remarks>
/// <param name="app">宿主 Web 应用</param>
internal sealed class FurionHostModulePipeline(WebApplication app) : IFurionModulePipeline
{
    /// <inheritdoc />
    public IServiceProvider Services => app.Services;

    /// <inheritdoc />
    public IServiceProvider ApplicationServices
    {
        get => ((IApplicationBuilder)app).ApplicationServices;
        set => ((IApplicationBuilder)app).ApplicationServices = value;
    }

    /// <inheritdoc />
    public IFeatureCollection ServerFeatures => ((IApplicationBuilder)app).ServerFeatures;

    /// <inheritdoc />
    public IDictionary<string, object?> Properties => ((IApplicationBuilder)app).Properties;

    /// <inheritdoc />
    public ICollection<EndpointDataSource> DataSources => ((IEndpointRouteBuilder)app).DataSources;

    /// <inheritdoc />
    IServiceProvider IEndpointRouteBuilder.ServiceProvider => app.Services;

    /// <inheritdoc />
    IApplicationBuilder IEndpointRouteBuilder.CreateApplicationBuilder() => ((IEndpointRouteBuilder)app).CreateApplicationBuilder();

    /// <inheritdoc />
    public RequestDelegate Build() => ((IApplicationBuilder)app).Build();

    /// <inheritdoc />
    public IApplicationBuilder New() => ((IApplicationBuilder)app).New();

    /// <inheritdoc />
    public IApplicationBuilder Use(Func<RequestDelegate, RequestDelegate> middleware) => ((IApplicationBuilder)app).Use(middleware);
}
