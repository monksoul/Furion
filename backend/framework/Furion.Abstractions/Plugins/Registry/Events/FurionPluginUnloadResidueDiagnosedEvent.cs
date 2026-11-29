// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events.Records;
using Furion.Plugins.Residue;

namespace Furion.Plugins.Registry.Events;

/// <summary>
/// 插件卸载残留诊断完成事件
/// </summary>
/// <remarks>
/// 卸载诊断完成后发布。
/// 装载上下文未回收时，插件占用的内存不会释放。
/// 事件只带标识与结论，不引用插件程序集或类型。
/// </remarks>
[FurionEventLogLevel(LogLevel.Warning)]
public sealed class FurionPluginUnloadResidueDiagnosedEvent : FurionPluginEvent
{
    /// <summary>
    /// 初始化残留诊断完成事件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="status">残留状态</param>
    /// <param name="loadContextReclaimed">装载上下文是否已回收</param>
    /// <param name="leakCount">已定位的残留条目数</param>
    public FurionPluginUnloadResidueDiagnosedEvent(string pluginId, FurionPluginResidueStatus status, bool loadContextReclaimed, int leakCount) : base(pluginId)
    {
        Status = status;
        LoadContextReclaimed = loadContextReclaimed;
        LeakCount = leakCount;
        ErrorCode = FurionDefaults.PluginUnloadResidueCode;
    }

    /// <inheritdoc />
    public override string? Outcome => "residue";

    /// <summary>
    /// 残留状态
    /// </summary>
    public FurionPluginResidueStatus Status { get; }

    /// <summary>
    /// 装载上下文是否已回收
    /// </summary>
    public bool LoadContextReclaimed { get; }

    /// <summary>
    /// 已定位的残留条目数
    /// </summary>
    public int LeakCount { get; }
}
