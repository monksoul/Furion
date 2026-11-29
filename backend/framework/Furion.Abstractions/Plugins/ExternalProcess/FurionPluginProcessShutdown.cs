// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json.Serialization;

namespace Furion.Plugins.ExternalProcess;

/// <summary>
/// 进程型插件停止钩子声明
/// </summary>
public sealed class FurionPluginProcessShutdown
{
    /// <summary>
    /// 停止请求路径
    /// </summary>
    /// <remarks>
    /// 相对插件进程根地址。
    /// 默认 <c>/furion-shutdown</c>。
    /// </remarks>
    [JsonPropertyName("path")]
    public string Path { get; init; } = FurionPluginProcessDefaults.ShutdownPath;

    /// <summary>
    /// 停止请求的 HTTP 方法
    /// </summary>
    /// <remarks>
    /// 大写方法名，默认 <c>POST</c>。
    /// 调用失败或超时仍会终止整棵进程树。
    /// </remarks>
    [JsonPropertyName("method")]
    public string Method { get; init; } = "POST";
}
