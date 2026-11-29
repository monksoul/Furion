// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Samples.PluginDemo;

/// <summary>
/// 插件运行统计
/// </summary>
public sealed class DemoStats
{
    /// <summary>
    /// 后台心跳次数
    /// </summary>
    public long Heartbeats { get; init; }

    /// <summary>
    /// 事件处理次数
    /// </summary>
    public long Pings { get; init; }
}
