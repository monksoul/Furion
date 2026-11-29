// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Samples.PluginDemo.Models;

/// <summary>
/// 首页模型
/// </summary>
public sealed class HomeModel
{
    /// <summary>
    /// 标题，默认值为 "Sample Plugin"
    /// </summary>
    public string Title { get; init; } = "Sample Plugin";

    /// <summary>
    /// 欢迎语
    /// </summary>
    public string? Message { get; init; }

    /// <summary>
    /// 心跳后台任务已执行次数
    /// </summary>
    public long Heartbeats { get; init; }

    /// <summary>
    /// 已收到的问候事件次数
    /// </summary>
    public long Pings { get; init; }
}
