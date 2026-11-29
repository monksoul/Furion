// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Samples.PluginDemo;

/// <summary>
/// 插件运行计数
/// </summary>
public static class DemoState
{
    /// <summary>
    /// 心跳计数
    /// </summary>
    private static long s_heartbeats;

    /// <summary>
    /// 事件计数
    /// </summary>
    private static long s_pings;

    /// <summary>
    /// 心跳次数
    /// </summary>
    public static long Heartbeats => Interlocked.Read(ref s_heartbeats);

    /// <summary>
    /// 事件次数
    /// </summary>
    public static long Pings => Interlocked.Read(ref s_pings);

    /// <summary>
    /// 累加一次心跳
    /// </summary>
    /// <returns>累加后的心跳次数</returns>
    public static long TickHeartbeat() => Interlocked.Increment(ref s_heartbeats);

    /// <summary>
    /// 累加一次事件
    /// </summary>
    /// <returns>累加后的事件次数</returns>
    public static long TickPing() => Interlocked.Increment(ref s_pings);
}
