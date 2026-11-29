// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Scope;

/// <summary>
/// 插件自己的环境
/// </summary>
/// <remarks>
/// 只提供当前插件自己的标识、路径与配置节，不提供其他插件的路径查询。
/// 开发期直载与安装后运行，路径规则与配置节相同。
/// </remarks>
public interface IFurionPluginEnvironment
{
    /// <summary>
    /// 插件标识
    /// </summary>
    string PluginId { get; }

    /// <summary>
    /// 插件安装目录
    /// </summary>
    /// <remarks>
    /// 绝对路径，指向当前插件文件所在目录，不是所有插件的共同父目录。
    /// </remarks>
    string InstallPath { get; }

    /// <summary>
    /// 插件数据目录
    /// </summary>
    /// <remarks>
    /// 绝对路径，在宿主数据目录下按插件标识隔离。
    /// 安装目录只读，需要长期保存的状态写这里。
    /// </remarks>
    string DataPath { get; }

    /// <summary>
    /// 插件配置节
    /// </summary>
    /// <remarks>
    /// 指向 Furion:Plugins:{插件标识}，不包含宿主根配置。
    /// </remarks>
    IConfiguration Configuration { get; }
}
