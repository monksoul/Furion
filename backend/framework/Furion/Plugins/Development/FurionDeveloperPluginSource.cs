// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Development;

/// <summary>
/// 开发模式插件来源，越靠前优先级越高
/// </summary>
/// <remarks>
/// 没有开发模式来源时，安装目录与随宿主分发目录照常生效。
/// </remarks>
internal enum FurionDeveloperPluginSource
{
    /// <summary>
    /// 宿主显式配置的 <see cref="FurionPluginHostOptions.DeveloperPaths" /> 目录
    /// </summary>
    Explicit,

    /// <summary>
    /// 环境变量 <see cref="FurionDefaults.DeveloperPathsVariable"/> 声明的目录
    /// </summary>
    Environment,

    /// <summary>
    /// 约定目录通配扫描所得
    /// </summary>
    Root,

    /// <summary>
    /// 宿主基目录向上自动探测所得
    /// </summary>
    AutoDiscovery,

    /// <summary>
    /// 无开发模式来源的生产路径
    /// </summary>
    Production
}
