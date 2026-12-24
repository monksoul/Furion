// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json.Serialization;

namespace Furion.Sandbox.Models;

/// <summary>
/// 插件详情
/// </summary>
/// <remarks>
/// 序列化后属性名为 camelCase。
/// 空集合给空数组，缺失标量给空。
/// </remarks>
/// <param name="Identity">插件身份与运行状态</param>
/// <param name="About">插件简介与作者信息</param>
/// <param name="Deployment">插件运行与部署形状</param>
/// <param name="Dependencies">插件依赖清单</param>
/// <param name="NuGetPackages">随包 NuGet 依赖清单，键为包标识、值为精确版本</param>
/// <param name="Endpoints">插件公开端点清单</param>
/// <param name="Signature">作者签名信息</param>
/// <param name="Licensing">商业许可策略，未声明为空</param>
/// <param name="Documents">插件根文档，未提供时为空</param>
public sealed record FurionSandboxPluginDetail(
    FurionSandboxPluginIdentity Identity,
    FurionSandboxPluginAbout About,
    FurionSandboxPluginDeployment Deployment,
    IReadOnlyList<FurionSandboxPluginDependency> Dependencies,
    [property: JsonPropertyName("nugetPackages")] IReadOnlyDictionary<string, string> NuGetPackages,
    IReadOnlyList<FurionSandboxPluginEndpoint> Endpoints,
    FurionSandboxPluginSignature Signature,
    FurionSandboxPluginLicensing? Licensing,
    FurionSandboxPluginDocuments? Documents = null)
{
    /// <summary>
    /// 依赖当前插件的插件标识清单
    /// </summary>
    public IReadOnlyList<string> Dependents { get; init; } = [];
}

/// <summary>
/// 插件根文档
/// </summary>
/// <param name="Readme">README 文本，未提供时为空</param>
/// <param name="License">LICENSE 文本，未提供时为空</param>
/// <param name="Changelog">CHANGELOG 文本，未提供时为空</param>
public sealed record FurionSandboxPluginDocuments(
    string? Readme,
    string? License,
    string? Changelog);

/// <summary>
/// 插件身份
/// </summary>
/// <remarks>
/// 失败摘要只在状态为 failed 时有值。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="Name">展示名称</param>
/// <param name="Version">语义化版本</param>
/// <param name="State">运行状态小写标识</param>
/// <param name="Source">来源标识，installed 为安装账本，developer 为开发模式直载</param>
/// <param name="Failure">失败摘要，正常时为空</param>
/// <param name="TrustStatus">作者信任状态，取值 unsigned、trusted、untrusted 或 unknown</param>
/// <param name="InstalledAtUtc">安装时间，UTC 时间</param>
public sealed record FurionSandboxPluginIdentity(
    string PluginId,
    string Name,
    string Version,
    string State,
    string Source,
    string? Failure,
    string TrustStatus,
    DateTimeOffset InstalledAtUtc);

/// <summary>
/// 插件简介
/// </summary>
/// <remarks>
/// 全部字段来自清单，未声明时为空。
/// </remarks>
/// <param name="Description">功能描述</param>
/// <param name="Author">作者</param>
/// <param name="Company">所属公司</param>
/// <param name="ContactEmail">联系邮箱</param>
/// <param name="ContactUrl">联系网址</param>
/// <param name="License">许可证 SPDX 标识</param>
/// <param name="Repository">源码仓库地址</param>
/// <param name="TargetFurionVersion">目标 Furion 大版本</param>
/// <param name="IconUrl">图标地址，需带管理面令牌读取，未声明图标时为空</param>
/// <param name="Homepage">项目主页，未声明为空</param>
public sealed record FurionSandboxPluginAbout(
    string? Description,
    string? Author,
    string? Company,
    string? ContactEmail,
    string? ContactUrl,
    string? License,
    string? Repository,
    string? TargetFurionVersion,
    string? IconUrl,
    string? Homepage)
{
    /// <summary>
    /// 插件标签
    /// </summary>
    /// <remarks>
    /// 清单未声明时为空数组。
    /// </remarks>
    public IReadOnlyList<string> Tags { get; init; } = [];
}

/// <summary>
/// 插件部署形状
/// </summary>
/// <remarks>
/// 形状取值 <c>inProcess</c>、<c>process</c> 或 <c>frontend</c>。
/// </remarks>
/// <param name="Shape">插件形状标识</param>
/// <param name="Slot">路由挂载槽位</param>
/// <param name="Entry">入口程序集文件名，进程型与纯前端型为空</param>
/// <param name="System">是否系统级插件</param>
/// <param name="HasFrontend">是否声明了前端资源</param>
/// <param name="HasProcess">是否声明了进程启动节</param>
/// <param name="TargetFrameworks">目标框架清单</param>
/// <param name="SharedContracts">共享契约程序集清单</param>
/// <param name="HostAssemblies">宿主提供程序集清单</param>
/// <param name="AdministrationContracts">管理面契约类型清单</param>
public sealed record FurionSandboxPluginDeployment(
    string Shape,
    string Slot,
    string? Entry,
    bool System,
    bool HasFrontend,
    bool HasProcess,
    IReadOnlyList<string> TargetFrameworks,
    IReadOnlyList<string> SharedContracts,
    IReadOnlyList<string> HostAssemblies,
    IReadOnlyList<string> AdministrationContracts)
{
    /// <summary>
    /// 插件根地址落点，未声明时为空
    /// </summary>
    public string? Home { get; init; }
}

/// <summary>
/// 插件依赖条目
/// </summary>
/// <remarks>
/// 约束为版本区间的可读文本，无约束时为 <c>any version</c>。
/// </remarks>
/// <param name="Id">依赖插件标识</param>
/// <param name="Constraint">版本约束可读描述</param>
public sealed record FurionSandboxPluginDependency(
    string Id,
    string Constraint);

/// <summary>
/// 插件公开端点条目
/// </summary>
/// <remarks>
/// 权限为空且匿名访问为假表示登录后即可访问。
/// 匿名访问为真时跳过全部认证检查。
/// </remarks>
/// <param name="Method">HTTP 方法</param>
/// <param name="Path">端点路径</param>
/// <param name="Permission">访问所需权限短码</param>
/// <param name="Anonymous">是否允许匿名访问</param>
/// <param name="Description">端点说明，未声明时为空</param>
public sealed record FurionSandboxPluginEndpoint(
    string Method,
    string Path,
    string? Permission,
    bool Anonymous,
    string? Description)
{
    /// <summary>
    /// 请求完整性签名方案，未声明时为空
    /// </summary>
    public string? Integrity { get; init; }

    /// <summary>
    /// 是否只接受已验签的插件调用方，默认假
    /// </summary>
    public bool InteropOnly { get; init; }

    /// <summary>
    /// 允许调用的插件标识清单，默认空
    /// </summary>
    public IReadOnlyList<string> InteropCallers { get; init; } = [];

    /// <summary>
    /// 接受的令牌所属域清单，默认空
    /// </summary>
    /// <remarks>
    /// 空表示只接受宿主域。
    /// </remarks>
    public IReadOnlyList<string> Realms { get; init; } = [];
}

/// <summary>
/// 插件作者签名
/// </summary>
/// <remarks>
/// 未签名时署名、指纹与签名时间都为空。
/// 签名时间为 UTC 时间。
/// </remarks>
/// <param name="Signed">是否携带作者签名</param>
/// <param name="Signer">作者署名</param>
/// <param name="Fingerprint">作者公钥指纹</param>
/// <param name="SignedAt">签名时间</param>
public sealed record FurionSandboxPluginSignature(
    bool Signed,
    string? Signer,
    string? Fingerprint,
    DateTimeOffset? SignedAt);

/// <summary>
/// 插件商业许可策略
/// </summary>
/// <remarks>
/// 要求为真时是付费插件，激活必须持有宿主绑定许可。
/// </remarks>
/// <param name="Required">是否必须持有宿主绑定许可</param>
public sealed record FurionSandboxPluginLicensing(
    bool Required);
