// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.ExternalProcess;

/// <summary>
/// 进程型插件与宿主之间的协议默认值
/// </summary>
/// <remarks>
/// 子进程提供端点或读取端口时引用本类型，不要抄写字面量。
/// 清单未声明对应项时，宿主按这里的默认值约定子进程。
/// </remarks>
public static class FurionPluginProcessDefaults
{
    /// <summary>
    /// 未声明端口时自动提供的主端口环境变量名
    /// </summary>
    /// <remarks>
    /// 值为 <c>MAIN_PORT</c>。
    /// </remarks>
    public const string MainPortName = "MAIN_PORT";

    /// <summary>
    /// 健康探针默认路径
    /// </summary>
    /// <remarks>
    /// 值为 <c>/furion-healthz</c>。
    /// </remarks>
    public const string HealthPath = "/furion-healthz";

    /// <summary>
    /// 停止钩子默认路径
    /// </summary>
    /// <remarks>
    /// 值为 <c>/furion-shutdown</c>。
    /// </remarks>
    public const string ShutdownPath = "/furion-shutdown";

    /// <summary>
    /// 事件桥路径
    /// </summary>
    /// <remarks>
    /// 值为 <c>/furion-events</c>。
    /// </remarks>
    public const string EventsPath = "/furion-events";
}
