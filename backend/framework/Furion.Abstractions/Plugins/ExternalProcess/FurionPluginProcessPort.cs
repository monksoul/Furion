// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json.Serialization;

namespace Furion.Plugins.ExternalProcess;

/// <summary>
/// 进程型插件端口声明
/// </summary>
/// <remarks>
/// 只声明端口名，实际端口由宿主分配。
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class FurionPluginProcessPort
{
    /// <summary>
    /// 端口名
    /// </summary>
    /// <remarks>
    /// 宿主用这个名称作为环境变量名注入实际端口。
    /// 必填。
    /// </remarks>
    [JsonPropertyName("as")]
    public required string Name { get; init; }
}
