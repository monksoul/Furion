// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tenancy;

/// <summary>
/// 租户解析选项
/// </summary>
/// <remarks>
/// 配置节 <c>Furion:Tenant</c>。
/// 某个来源的取值置空即关闭对应来源。
/// </remarks>
public sealed class FurionTenantOptions
{
    /// <summary>
    /// 租户声明类型
    /// </summary>
    /// <remarks>
    /// 默认 <c>tenant_id</c>。
    /// 置空或空白即关闭声明来源。
    /// </remarks>
    public string? ClaimType { get; set; } = FurionDefaults.TenantClaimType;

    /// <summary>
    /// 租户请求头名
    /// </summary>
    /// <remarks>
    /// 默认空，置空或空白即关闭请求头来源，租户只从令牌声明与子域解析。
    /// 常用值 <c>X-Furion-Tenant</c>。
    /// 开启前必须确认网关已清洗请求头，否则调用方可自报任意租户。
    /// </remarks>
    public string? HeaderName { get; set; }

    /// <summary>
    /// 是否允许未认证请求用请求头自报租户
    /// </summary>
    /// <remarks>
    /// 默认假。
    /// 只应在请求头已由可信网关清洗的部署里开启，否则会破坏租户隔离。
    /// </remarks>
    public bool AllowUnauthenticatedHeader { get; set; }

    /// <summary>
    /// 是否启用子域来源解析
    /// </summary>
    /// <remarks>
    /// 默认假。
    /// 开启后取主机名最左一段作为租户标识。
    /// 只有三级及以上标签的主机名才解析，IP 与二级域名不解析。
    /// </remarks>
    public bool EnableSubdomainResolution { get; set; }
}
