// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using Furion.Plugins.Runtime.ExternalProcess;
using Furion.Plugins.Storage;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件激活所需的最小上下文
/// </summary>
internal interface IFurionPluginActivationContext
{
    /// <summary>
    /// 宿主选项
    /// </summary>
    FurionOptions Options { get; }

    /// <summary>
    /// 宿主环境
    /// </summary>
    IHostEnvironment Environment { get; }

    /// <summary>
    /// 插件记录存储
    /// </summary>
    IFurionPluginStore Store { get; }

    /// <summary>
    /// 插件装载宿主
    /// </summary>
    IFurionPluginHost Host { get; }

    /// <summary>
    /// 外部进程宿主，未启用时为空
    /// </summary>
    FurionExternalProcessHost? ExternalProcessHost { get; }

    /// <summary>
    /// 文件回收器
    /// </summary>
    FurionPluginReclaimer Reclaimer { get; }

    /// <summary>
    /// 替换内存里的插件记录
    /// </summary>
    /// <param name="record">新记录</param>
    void SetRecord(FurionPluginRecord record);

    /// <summary>
    /// 刷新前端挂载缓存
    /// </summary>
    void RefreshMountCaches();

    /// <summary>
    /// 登记待重启条目
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">插件版本</param>
    /// <param name="reason">待重启原因</param>
    void RegisterPendingRestart(string pluginId, string version, string reason);

    /// <summary>
    /// 安排失败激活的装载上下文回收
    /// </summary>
    /// <remarks>
    /// 回收在后台执行，调用立即返回。
    /// 当场回收不了时插件进入待重启。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">插件版本</param>
    /// <param name="loadContextReference">本次装载上下文弱引用</param>
    void ScheduleReclamation(string pluginId, string version, WeakReference<AssemblyLoadContext> loadContextReference);

    /// <summary>
    /// 进程型插件意外退出收尾
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="exitCode">退出码</param>
    Task HandleExternalProcessUnexpectedExitAsync(string pluginId, int exitCode);
}
