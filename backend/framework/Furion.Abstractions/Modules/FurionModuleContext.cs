// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 模块上下文
/// </summary>
/// <remarks>
/// 模块构建期与应用期共用的基础信息。
/// 插件模块从 <see cref="PluginEnvironment"/> 读取自己的标识、路径与配置节。
/// </remarks>
public abstract class FurionModuleContext
{
    /// <summary>
    /// 创建模块上下文
    /// </summary>
    /// <param name="pluginEnvironment">插件环境，宿主与平台模块为空</param>
    /// <param name="configuration">宿主根配置</param>
    /// <param name="options">大脑配置，插件模块传独立快照</param>
    /// <param name="loggerFactory">日志工厂</param>
    /// <exception cref="ArgumentNullException">宿主配置、大脑配置或日志工厂为空时抛出</exception>
    internal FurionModuleContext(
        IFurionPluginEnvironment? pluginEnvironment,
        IConfiguration configuration,
        FurionOptions options,
        ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        PluginEnvironment = pluginEnvironment;
        Configuration = configuration;
        Options = options;
        LoggerFactory = loggerFactory;
    }

    /// <summary>
    /// 插件环境
    /// </summary>
    /// <remarks>
    /// 宿主与平台模块为空。
    /// 插件贡献的模块拿到所属插件自己的环境。
    /// </remarks>
    public IFurionPluginEnvironment? PluginEnvironment { get; }

    /// <summary>
    /// 宿主根配置
    /// </summary>
    /// <remarks>
    /// 宿主根配置读本属性。
    /// 插件自己的配置节从 <see cref="PluginEnvironment"/> 取。
    /// </remarks>
    public IConfiguration Configuration { get; }

    /// <summary>
    /// 大脑配置
    /// </summary>
    /// <remarks>
    /// 只对大脑与平台模块开放，插件模块用 <see cref="PluginEnvironment"/> 里的配置节。
    /// </remarks>
    internal FurionOptions Options { get; }

    /// <summary>
    /// 日志工厂
    /// </summary>
    public ILoggerFactory LoggerFactory { get; }
}
