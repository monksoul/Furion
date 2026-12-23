// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Models;

/// <summary>
/// 访问管理面状态
/// </summary>
/// <remarks>
/// 没有插件提供访问管理面时 <c>Available</c> 为假。
/// </remarks>
/// <param name="Available">是否有插件提供访问管理面</param>
/// <param name="ProviderPluginId">提供方插件标识，没有提供方时为空</param>
public sealed record FurionSandboxAccessStatus(bool Available, string? ProviderPluginId);

/// <summary>
/// 新建实体的标识结果
/// </summary>
/// <param name="Id">新实体标识</param>
public sealed record FurionSandboxAccessCreated(string Id);

/// <summary>
/// 重置用户口令请求
/// </summary>
/// <param name="NewPassword">新明文口令</param>
public sealed record FurionSandboxAccessPasswordRequest(string NewPassword);

/// <summary>
/// 用户角色分配请求
/// </summary>
/// <param name="RoleIds">角色标识清单，空清单表示清空分配</param>
public sealed record FurionSandboxAccessRoleIdsRequest(IReadOnlyList<string>? RoleIds);

/// <summary>
/// 角色权限授予请求
/// </summary>
/// <param name="Permissions">完整权限码清单，空清单表示清空授予</param>
public sealed record FurionSandboxAccessPermissionsRequest(IReadOnlyList<string>? Permissions);
