// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules.Activation;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Web.Endpoints;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 把插件端点的请求限制在插件服务范围里
/// </summary>
/// <remarks>
/// 插件前缀下的请求只能解析插件服务与宿主公开服务。
/// 作用域随请求结束释放，卡住时按超时放弃，不拖住请求结束。
/// 响应完成后的回调仍能使用请求作用域。
/// </remarks>
[FurionModule(After = [typeof(FurionRoutingModule), typeof(FurionRequestServicesModule), typeof(FurionCoreServicesModule)])]
internal sealed class FurionPluginServiceScopeModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        var services = context.App.ApplicationServices;
        var registry = services.GetRequiredService<FurionDynamicServiceRegistry>();
        var identityProvider = services.GetService<IFurionPluginIdentityProvider>();
        var pluginRegistry = services.GetRequiredService<IFurionPluginRegistry>();
        var pipelineTable = services.GetRequiredService<FurionPluginPipelineTable>();
        var crossPluginResolver = services.GetRequiredService<FurionCrossPluginResolver>();
        var options = services.GetRequiredService<FurionOptions>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(FurionLogCategories.Watchdog);
        var timeProvider = services.GetService<TimeProvider>() ?? TimeProvider.System;

        context.App.Use(async (httpContext, inner) =>
        {
            var pluginId = httpContext.GetEndpoint()?.Metadata.GetMetadata<FurionPluginEndpointMetadata>()?.PluginId;
            if (pluginId is null && TryResolvePluginOwnedPrefix(httpContext, pipelineTable, options, out var ownedPluginId))
            {
                pluginId = ownedPluginId;
            }

            if (pluginId is null || !FurionPluginScopeMarker.TryBegin(httpContext))
            {
                await inner(httpContext);
                return;
            }

            var bridgedServices = httpContext.RequestServices;
            var hostServices = (bridgedServices as FurionRequestServiceProvider)?.HostServices ?? bridgedServices;
            var hostHandle = new FurionRequestHostHandle(hostServices);
            var requestHostScope = registry.BeginRequestHostScope(hostHandle);
            try
            {
                IServiceScope pluginScope;
                try
                {
                    pluginScope = registry.CreatePluginScope(pluginId);
                }
                catch (Exception exception) when (exception is FurionPluginNotFoundException or InvalidOperationException or ObjectDisposedException)
                {
                    httpContext.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                try
                {
                    httpContext.Response.RegisterForDisposeAsync(new FurionGuardedDisposableResource(pluginScope, pluginId, options.PluginHost.RequestDisposeTimeout, logger, timeProvider));
                }
                catch
                {
                    if (pluginScope is IAsyncDisposable asynchronous)
                    {
                        await asynchronous.DisposeAsync().ConfigureAwait(false);
                    }
                    else
                    {
                        pluginScope.Dispose();
                    }

                    throw;
                }

                var frontendManifest = pluginRegistry.FindActive(pluginId)?.Manifest;
                var grantHostPlatformServices = frontendManifest?.MountAt is FurionPluginMountSlot.Root or FurionPluginMountSlot.Admin;
                var grantPluginAdministration = frontendManifest?.MountAt is FurionPluginMountSlot.Admin;
                var administrationBoundary = hostServices.GetService<FurionPluginAdministrationBoundary>();
                httpContext.RequestServices = new FurionPluginServiceScope(pluginId, () => pluginScope.ServiceProvider, hostServices, identityProvider, crossPluginResolver.Resolve, grantHostPlatformServices, grantPluginAdministration, crossPluginCanResolve: crossPluginResolver.CanResolve, isProtectedAdministrationContract: administrationBoundary is null ? null : type => administrationBoundary.IsProtectedFor(pluginId, type), hostRequestServices: bridgedServices);
                await FurionAmbientPluginContext.RunAsync(pluginId, () => inner(httpContext)).ConfigureAwait(false);
            }
            finally
            {
                hostHandle.Clear();
                requestHostScope?.Dispose();
            }
        });
    }

    /// <summary>
    /// 按插件前缀判定这次请求归属哪个插件
    /// </summary>
    /// <remarks>
    /// 普通插件只认比统一路由前缀更长的 <c>{前缀}/{插件标识}</c>。
    /// 根槽前缀为空，只有非平台保留路径才归属根槽插件。
    /// 管理槽前缀就是统一路由前缀，与宿主共用路径空间，不按前缀认领。
    /// </remarks>
    /// <param name="httpContext">HTTP 上下文</param>
    /// <param name="pipelineTable">插件中间件登记表</param>
    /// <param name="options">大脑配置，提供统一路由前缀</param>
    /// <param name="pluginId">命中时返回归属插件标识</param>
    /// <returns>路径命中插件前缀时返回真</returns>
    private static bool TryResolvePluginOwnedPrefix(HttpContext httpContext, FurionPluginPipelineTable pipelineTable, FurionOptions options, [NotNullWhen(true)] out string? pluginId)
    {
        pluginId = null;
        if (!pipelineTable.TryResolve(httpContext.Request.Path, out var entry))
        {
            return false;
        }

        if (entry.Prefix.Length > options.RoutePrefix.Length || entry.Prefix.Length == 0
            && !FurionReservedPathPolicy.IsPlatformPath(httpContext.Request.Path, options.RoutePrefix))
        {
            pluginId = entry.PluginId;
            return true;
        }

        return false;
    }
}
