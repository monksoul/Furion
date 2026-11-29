// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 插件边界调用描述的工厂
/// </summary>
/// <remarks>
/// 查不到归属插件时算作大脑自身。
/// 调用限时取配置里的插件端点调用限时，取消令牌取请求中止令牌。
/// 传 HTTP 上下文时执行上下文随调用流动，传空时不流动。
/// </remarks>
internal static class FurionPluginBoundaryCall
{
    /// <summary>
    /// 组装一次插件契约边界调用描述
    /// </summary>
    /// <param name="services">请求服务提供器</param>
    /// <param name="httpContext">HTTP 上下文，后台路径时为空</param>
    /// <param name="contractType">被调用的契约类型</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="phase">调用阶段，取看门狗阶段常量</param>
    /// <returns>插件边界调用描述</returns>
    /// <exception cref="ArgumentNullException">服务提供器、契约类型或日志记录器为空时抛出</exception>
    public static FurionPluginGuardCall Create(IServiceProvider services, HttpContext? httpContext, Type contractType, ILogger logger, string phase)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(contractType);
        ArgumentNullException.ThrowIfNull(logger);

        var registry = services.GetService<FurionDynamicServiceRegistry>();
        var pluginId = registry?.FindOwner(contractType) ?? FurionDefaults.BrainId;
        return Create(services, httpContext, pluginId, logger, phase);
    }

    /// <summary>
    /// 组装指定归属插件的契约调用描述
    /// </summary>
    /// <remarks>
    /// 同一契约由多个插件提供时用这个重载，按调用方已知的插件标识归属。
    /// </remarks>
    /// <param name="services">请求服务提供器</param>
    /// <param name="httpContext">HTTP 上下文，后台路径时为空</param>
    /// <param name="pluginId">被调用实现的归属插件标识</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="phase">调用阶段，取看门狗阶段常量</param>
    /// <returns>插件边界调用描述</returns>
    /// <exception cref="ArgumentNullException">必填参数为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public static FurionPluginGuardCall Create(IServiceProvider services, HttpContext? httpContext, string pluginId, ILogger logger, string phase)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(logger);

        var options = services.GetService<FurionOptions>() ?? new FurionOptions();
        var timeProvider = services.GetService<TimeProvider>() ?? TimeProvider.System;
        var cancellationToken = httpContext?.RequestAborted ?? CancellationToken.None;
        return new FurionPluginGuardCall(pluginId, phase, options.PluginCall.InvocationTimeout, logger, timeProvider, CancellationToken: cancellationToken, FlowExecutionContext: httpContext is not null);
    }
}
