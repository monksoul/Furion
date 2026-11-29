// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 端点所需权限声明
/// </summary>
/// <remarks>
/// 贴到控制器类或动作上，最小 API 用 <c>RequireFurionPermission</c>。
/// 权限写业务短码，大脑按归属插件标识拼成完整码，已带本插件前缀时不重复拼接。
/// 显式 <c>AllowAnonymous</c> 优先，未声明的端点是否要求登录由宿主原生授权配置决定。
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class FurionPermissionAttribute : Attribute
{
    /// <summary>
    /// 初始化端点权限声明
    /// </summary>
    /// <param name="permission">所需权限业务短码</param>
    /// <param name="displayName">人类可读名称，默认空表示按权限标识自动生成</param>
    /// <exception cref="ArgumentException">权限短码为空或只含空白时抛出</exception>
    public FurionPermissionAttribute(string permission, string? displayName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        Permission = permission;
        DisplayName = displayName;
    }

    /// <summary>
    /// 所需权限业务短码
    /// </summary>
    public string Permission { get; }

    /// <summary>
    /// 人类可读名称
    /// </summary>
    public string? DisplayName { get; }

    /// <summary>
    /// 更详细的权限说明，缺省时不展示
    /// </summary>
    public string? Description { get; init; }
}
