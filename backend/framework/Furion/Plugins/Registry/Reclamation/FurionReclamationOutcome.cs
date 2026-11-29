// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件卸载后回收装载上下文与目录的结果
/// </summary>
internal enum FurionReclamationOutcome
{
    /// <summary>
    /// 要求删除的目录都已删除
    /// </summary>
    Removed,

    /// <summary>
    /// 卸载窗口结束后装载上下文仍存活
    /// </summary>
    ContextNotReclaimed,

    /// <summary>
    /// 目录仍被占用，删除交给待清理清单重试
    /// </summary>
    Timeout,

    /// <summary>
    /// 没有要删除的目录，装载上下文已回收
    /// </summary>
    NothingToRemove,
}
