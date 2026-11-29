// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Residue;

/// <summary>
/// 插件卸载后的残留状态
/// </summary>
/// <remarks>
/// 由卸载诊断给出，说明可回收装载上下文是否已回收。
/// </remarks>
public enum FurionPluginResidueStatus
{
    /// <summary>
    /// 未设置或旧数据无法识别
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 装载上下文已回收，卸载零残留
    /// </summary>
    Clean = 1,

    /// <summary>
    /// 装载上下文未回收，重启宿主清理
    /// </summary>
    RestartPending = 2,

    /// <summary>
    /// 装载上下文未回收，疑似有残留
    /// </summary>
    LeakSuspected = 3,

    /// <summary>
    /// 没有进程内装载上下文，不适用回收判定
    /// </summary>
    /// <remarks>
    /// 纯前端型插件与进程型插件在卸载时不产生可回收装载上下文。
    /// 该状态表示没有做过回收确认，不代表已经零残留。
    /// </remarks>
    NoLoadContext = 4
}
