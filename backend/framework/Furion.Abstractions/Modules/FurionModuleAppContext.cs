// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Hosting;

namespace Furion.Modules;

/// <summary>
/// 模块应用期上下文
/// </summary>
/// <remarks>
/// 宿主与平台模块的上下文在宿主构建完成后、启动前创建。
/// 插件模块的上下文在插件激活时创建。
/// </remarks>
public sealed class FurionModuleAppContext : FurionModuleContext
{
    /// <summary>
    /// 创建模块应用期上下文
    /// </summary>
    /// <param name="pluginEnvironment">插件环境，宿主与平台模块为空</param>
    /// <param name="pipeline">模块装配管道</param>
    /// <param name="options">大脑配置</param>
    /// <param name="loggerFactory">日志工厂</param>
    /// <exception cref="ArgumentNullException">装配管道、大脑配置或日志工厂为空时抛出</exception>
    /// <exception cref="InvalidOperationException">宿主容器没有注册宿主环境或宿主根配置时抛出</exception>
    internal FurionModuleAppContext(
        IFurionPluginEnvironment? pluginEnvironment,
        IFurionModulePipeline pipeline,
        FurionOptions options,
        ILoggerFactory loggerFactory)
        : base(pluginEnvironment, ResolveConfiguration(pipeline), options, loggerFactory)
    {
        App = pipeline;
        ApplicationServices = pipeline.ApplicationServices;
        Environment = ApplicationServices.GetRequiredService<IWebHostEnvironment>();
    }

    /// <summary>
    /// 创建插件模块应用期上下文
    /// </summary>
    /// <param name="pluginEnvironment">插件环境</param>
    /// <param name="pipeline">模块装配管道</param>
    /// <param name="options">大脑配置</param>
    /// <param name="loggerFactory">日志工厂</param>
    /// <param name="hostServices">宿主根容器</param>
    /// <exception cref="ArgumentNullException">必填参数为空时抛出</exception>
    /// <exception cref="InvalidOperationException">宿主容器没有注册宿主环境或宿主根配置时抛出</exception>
    internal FurionModuleAppContext(
        IFurionPluginEnvironment? pluginEnvironment,
        IFurionModulePipeline pipeline,
        FurionOptions options,
        ILoggerFactory loggerFactory,
        IServiceProvider hostServices)
        : base(pluginEnvironment, ResolveConfiguration(pipeline), options, loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(hostServices);
        App = pipeline;
        ApplicationServices = pipeline.ApplicationServices;
        Environment = hostServices.GetRequiredService<IWebHostEnvironment>();
    }

    /// <summary>
    /// 模块装配管道
    /// </summary>
    /// <remarks>
    /// 宿主与平台模块装配宿主原生管道。
    /// 插件模块装配绑定插件标识的受控管道，中间件和端点归入插件公开前缀。
    /// </remarks>
    public IFurionModulePipeline App { get; }

    /// <summary>
    /// 模块作用域的服务提供器
    /// </summary>
    /// <remarks>
    /// 宿主模块为宿主根容器，插件模块为插件服务提供器。
    /// </remarks>
    public IServiceProvider ApplicationServices { get; }

    /// <summary>
    /// 宿主环境
    /// </summary>
    public IWebHostEnvironment Environment { get; }

    /// <summary>
    /// 解析宿主配置
    /// </summary>
    /// <param name="pipeline">模块装配管道</param>
    /// <returns>宿主配置</returns>
    /// <exception cref="ArgumentNullException">装配管道为空时抛出</exception>
    /// <exception cref="InvalidOperationException">宿主容器没有注册宿主根配置时抛出</exception>
    private static IConfiguration ResolveConfiguration(IFurionModulePipeline pipeline)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        return pipeline.ApplicationServices.GetRequiredService<IConfiguration>();
    }
}
