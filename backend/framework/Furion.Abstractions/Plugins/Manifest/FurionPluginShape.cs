// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json.Serialization;

namespace Furion.Plugins.Manifest;

/// <summary>
/// 插件形态
/// </summary>
/// <remarks>
/// 决定插件的运行方式，默认进程内插件。
/// 入口、进程与前端声明必须与形态匹配，不合法时拒绝安装。
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter<FurionPluginShape>))]
public enum FurionPluginShape
{
    /// <summary>
    /// 未设置或旧数据无法识别
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 进程内插件
    /// </summary>
    /// <remarks>
    /// 宿主在本进程里装载入口程序集，卸载后可整体回收。
    /// 必须声明 <c>entry</c>，可声明 <c>frontend</c>。
    /// </remarks>
    [JsonStringEnumMemberName("inProcess")]
    InProcess = 1,

    /// <summary>
    /// 进程型插件
    /// </summary>
    /// <remarks>
    /// 插件运行在独立子进程。
    /// 必须声明 <c>process</c>。
    /// 不能声明 <c>entry</c>、<c>endpoints</c> 与 <c>frontend</c>。
    /// </remarks>
    [JsonStringEnumMemberName("process")]
    Process = 2,

    /// <summary>
    /// 纯前端插件
    /// </summary>
    /// <remarks>
    /// 只提供前端资源，没有入口程序集与运行时实例。
    /// 安装即激活，必须声明 <c>frontend</c>。
    /// </remarks>
    [JsonStringEnumMemberName("frontend")]
    Frontend = 3,
}
