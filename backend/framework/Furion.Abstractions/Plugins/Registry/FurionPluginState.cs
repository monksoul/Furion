// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件运行状态
/// </summary>
/// <remarks>
/// 每个插件在任一时刻只处于一种状态。
/// </remarks>
public enum FurionPluginState
{
    /// <summary>
    /// 未设置或旧数据无法识别
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 已安装但还没有启用
    /// </summary>
    Installed = 1,

    /// <summary>
    /// 已启用
    /// </summary>
    Enabled = 2,

    /// <summary>
    /// 已禁用，可以再次启用
    /// </summary>
    Disabled = 3,

    /// <summary>
    /// 启动失败或进程意外退出，可以再次启用
    /// </summary>
    Failed = 4
}
