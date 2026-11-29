// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 模块来源
/// </summary>
public enum FurionModuleSource
{
    /// <summary>
    /// 未设置或无法识别
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 平台自身模块
    /// </summary>
    Platform = 1,

    /// <summary>
    /// 宿主模块
    /// </summary>
    Host = 2,

    /// <summary>
    /// 插件贡献的模块
    /// </summary>
    Plugin = 3,
}
