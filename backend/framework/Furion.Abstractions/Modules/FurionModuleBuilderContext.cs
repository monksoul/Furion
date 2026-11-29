// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Documentation;
using Microsoft.AspNetCore.Hosting;

namespace Furion.Modules;

/// <summary>
/// 模块构建期上下文
/// </summary>
/// <remarks>
/// 模块用本上下文注册服务、读取配置和环境、添加日志。
/// 宿主模块拿到宿主服务集合，插件模块拿到按插件隔离的服务集合。
/// </remarks>
public sealed class FurionModuleBuilderContext : FurionModuleContext
{
    /// <summary>
    /// 创建模块构建期上下文
    /// </summary>
    /// <param name="pluginEnvironment">插件环境，宿主与平台模块为空</param>
    /// <param name="services">服务集合</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="logging">日志构建器</param>
    /// <param name="configuration">宿主根配置</param>
    /// <param name="options">大脑配置</param>
    /// <param name="loggerFactory">日志工厂</param>
    /// <exception cref="ArgumentNullException">必填参数为空时抛出</exception>
    internal FurionModuleBuilderContext(
        IFurionPluginEnvironment? pluginEnvironment,
        IServiceCollection services,
        IWebHostEnvironment environment,
        ILoggingBuilder logging,
        IConfiguration configuration,
        FurionOptions options,
        ILoggerFactory loggerFactory)
        : base(pluginEnvironment, configuration, options, loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(logging);
        Services = services;
        Environment = environment;
        Logging = logging;
    }

    /// <summary>
    /// 服务集合
    /// </summary>
    public IServiceCollection Services { get; }

    /// <summary>
    /// 宿主环境
    /// </summary>
    public IWebHostEnvironment Environment { get; }

    /// <summary>
    /// 已启用插件程序集与 XML 文档查询面
    /// </summary>
    /// <remarks>
    /// 插件模块可用，平台与宿主模块为空。
    /// </remarks>
    public IFurionPluginDocumentation? PluginDocumentation { get; init; }

    /// <summary>
    /// 日志构建器
    /// </summary>
    public ILoggingBuilder Logging { get; }
}
