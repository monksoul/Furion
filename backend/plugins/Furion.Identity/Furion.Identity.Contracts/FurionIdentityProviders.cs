// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity;

/// <summary>
/// 身份域内置凭据提供者标识
/// </summary>
/// <remarks>
/// 自定义认证方式用各自的提供者标识。
/// 本地用户名加口令固定用 <see cref="Local"/>。
/// </remarks>
public static class FurionIdentityProviders
{
    /// <summary>
    /// 本地用户名口令提供者标识
    /// </summary>
    public const string Local = "local";
}
