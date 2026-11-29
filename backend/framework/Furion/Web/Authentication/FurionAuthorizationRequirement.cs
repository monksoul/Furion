// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Authorization;

namespace Furion.Web.Authentication;

/// <summary>
/// 触发 Furion 授权判断的要求标记
/// </summary>
/// <remarks>
/// 已登录用户按端点声明的权限检查，通过后放行。
/// 插件调用方带签名，只能访问声明互调且没有权限要求的插件端点。
/// 大脑自身的端点只认平台用户。
/// </remarks>
internal sealed class FurionAuthorizationRequirement : IAuthorizationRequirement
{
    /// <summary>
    /// 共享单例
    /// </summary>
    public static readonly FurionAuthorizationRequirement Instance = new();

    /// <summary>
    /// 构造授权要求
    /// </summary>
    private FurionAuthorizationRequirement()
    {
    }
}
