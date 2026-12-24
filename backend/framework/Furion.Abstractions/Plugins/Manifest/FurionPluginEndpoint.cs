// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json.Serialization;

namespace Furion.Plugins.Manifest;

/// <summary>
/// 插件公开端点
/// </summary>
/// <remarks>
/// 处理器、静态文件、内联文本三者只能选一个。
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class FurionPluginEndpoint
{
    /// <summary>
    /// HTTP 方法
    /// </summary>
    /// <remarks>
    /// 如 GET、POST、PUT、DELETE。
    /// </remarks>
    [JsonPropertyName("method")]
    public required string Method { get; init; }

    /// <summary>
    /// 端点路径
    /// </summary>
    /// <remarks>
    /// 相对插件根地址，以 / 开头，如 /list。
    /// </remarks>
    [JsonPropertyName("path")]
    public required string Path { get; init; }

    /// <summary>
    /// 端点功能描述
    /// </summary>
    /// <remarks>
    /// 展示在接口文档里，可为空。
    /// </remarks>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>
    /// 访问所需权限标识
    /// </summary>
    /// <remarks>
    /// 只写业务短码，大脑按插件标识补全前缀。
    /// 已带前缀的内容不重复拼接。
    /// 为空且匿名访问为假表示登录后即可访问。
    /// </remarks>
    [JsonPropertyName("permission")]
    public string? Permission { get; init; }

    /// <summary>
    /// 端点处理器
    /// </summary>
    /// <remarks>
    /// 写法是类型全名后接冒号再接成员名，如 <c>Demo.Endpoints</c> 与 <c>Hello</c> 拼接。
    /// 方法必须是公开静态方法。
    /// 与 <see cref="File" />、<see cref="Text" /> 三者只能选一个。
    /// </remarks>
    [JsonPropertyName("handler")]
    public string? Handler { get; init; }

    /// <summary>
    /// 包内静态文件路径
    /// </summary>
    /// <remarks>
    /// 相对安装目录的路径，不能出现 .. 片段。
    /// 内容类型按文件扩展名推断。
    /// 与 <see cref="Handler" />、<see cref="Text" /> 三者只能选一个。
    /// </remarks>
    [JsonPropertyName("file")]
    public string? File { get; init; }

    /// <summary>
    /// 内联文本内容
    /// </summary>
    /// <remarks>
    /// 直接作为响应内容返回，不需要写代码。
    /// 内容类型由 <see cref="ContentType" /> 声明。
    /// 与 <see cref="Handler" />、<see cref="File" /> 三者只能选一个。
    /// </remarks>
    [JsonPropertyName("text")]
    public string? Text { get; init; }

    /// <summary>
    /// 内联文本内容类型
    /// </summary>
    /// <remarks>
    /// 只对 <see cref="Text" /> 端点生效，默认 <c>text/plain</c>。
    /// 可以是空串。
    /// </remarks>
    [JsonPropertyName("contentType")]
    public string? ContentType { get; init; }

    /// <summary>
    /// 是否允许匿名访问
    /// </summary>
    /// <remarks>
    /// 必须显式声明真或假，或用权限、互调面声明授权意图。
    /// 为真时跳过全部认证检查，与权限、完整性校验或互调面同存即拒绝。
    /// </remarks>
    [JsonPropertyName("anonymous")]
    public bool? Anonymous { get; init; }

    /// <summary>
    /// 请求完整性签名方案
    /// </summary>
    /// <remarks>
    /// 当前只支持 <c>hmac-sha256</c>。
    /// 为空表示不校验签名。
    /// </remarks>
    [JsonPropertyName("integrity")]
    public string? Integrity { get; init; }

    /// <summary>
    /// 是否只接受已验签的插件调用方
    /// </summary>
    /// <remarks>
    /// 默认假。
    /// 为真时只接受带插件调用头且验签通过的调用方，否则一律拒绝。
    /// 与匿名访问为真、权限或完整性校验不能同存。
    /// </remarks>
    [JsonPropertyName("interopOnly")]
    public bool InteropOnly { get; init; }

    /// <summary>
    /// 端点载荷来源
    /// </summary>
    /// <remarks>
    /// 三种来源恰好声明一种时给出对应来源。
    /// 未声明来源或声明多种来源时返回 <see cref="FurionPluginEndpointKind.Unknown" />。
    /// </remarks>
    [JsonIgnore]
    public FurionPluginEndpointKind Kind => (Handler is not null ? 1 : 0) + (File is not null ? 1 : 0) + (Text is not null ? 1 : 0) == 1
        ? Handler is not null
            ? FurionPluginEndpointKind.Handler
            : File is not null
                ? FurionPluginEndpointKind.File
                : FurionPluginEndpointKind.Text
        : FurionPluginEndpointKind.Unknown;

    /// <summary>
    /// 端点标签
    /// </summary>
    /// <remarks>
    /// 接口文档按标签分组，默认空列表表示不分组。
    /// </remarks>
    [JsonPropertyName("tags")]
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>
    /// 允许调用本端点的插件标识清单
    /// </summary>
    /// <remarks>
    /// 默认空列表表示不限定。
    /// 填了之后只接受清单内的调用方。
    /// 与匿名访问为真、权限或完整性校验不能同存。
    /// </remarks>
    [JsonPropertyName("interopCallers")]
    public IReadOnlyList<string> InteropCallers { get; init; } = [];

    /// <summary>
    /// 接受的令牌所属域
    /// </summary>
    /// <remarks>
    /// 默认空列表表示只接受宿主域。
    /// 元素可为 <c>host</c>、<c>self</c>、<c>*</c> 或插件标识。
    /// </remarks>
    [JsonPropertyName("realms")]
    public IReadOnlyList<string> Realms { get; init; } = [];

    /// <summary>
    /// 校验端点载荷来源互斥且恰好一种
    /// </summary>
    /// <exception cref="InvalidOperationException">未声明来源或同时声明多种来源时抛出</exception>
    internal void Validate()
    {
        var declarations = (Handler is not null ? 1 : 0) + (File is not null ? 1 : 0) + (Text is not null ? 1 : 0);
        if (declarations != 1)
        {
            throw new InvalidOperationException(
                $"Endpoint '{Method} {Path}' must declare exactly one of handler, file or text; it declares {declarations} sources.");
        }
    }
}
