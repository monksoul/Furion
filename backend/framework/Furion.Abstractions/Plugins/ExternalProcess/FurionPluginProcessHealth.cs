// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json.Serialization;

namespace Furion.Plugins.ExternalProcess;

/// <summary>
/// 进程型插件健康探针声明
/// </summary>
public sealed class FurionPluginProcessHealth
{
    /// <summary>
    /// 健康检查路径
    /// </summary>
    /// <remarks>
    /// 相对插件进程根地址。
    /// 默认 <c>/furion-healthz</c>。
    /// </remarks>
    [JsonPropertyName("path")]
    public string Path { get; init; } = FurionPluginProcessDefaults.HealthPath;

    /// <summary>
    /// 探测使用的端口名
    /// </summary>
    /// <remarks>
    /// 取端口声明里的名称，默认 <c>MAIN_PORT</c>。
    /// 找不到时用第一个已分配端口。
    /// </remarks>
    [JsonPropertyName("port")]
    public string Port { get; init; } = FurionPluginProcessDefaults.MainPortName;

    /// <summary>
    /// 探测间隔秒数
    /// </summary>
    /// <remarks>
    /// 默认 2 秒。
    /// </remarks>
    [JsonPropertyName("intervalSeconds")]
    public int IntervalSeconds { get; init; } = 2;

    /// <summary>
    /// 首次探测前的等待秒数
    /// </summary>
    /// <remarks>
    /// 默认 1 秒。
    /// </remarks>
    [JsonPropertyName("initialDelaySeconds")]
    public int InitialDelaySeconds { get; init; } = 1;
}
