// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using System.Security.Claims;

namespace Furion.Tests;

/// <summary>
/// 当前用户声明读取扩展的测试
/// </summary>
public sealed class FurionClaimsPrincipalExtensionsTests
{
    /// <summary>
    /// 验证有独立显示名声明时优先返回显示名
    /// </summary>
    [Test]
    public async Task GetDisplayName_UsesDedicatedClaim_WhenPresent()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "login-name"),
            new Claim(FurionDefaults.DisplayNameClaimType, "Display Name")
        ], "test"));

        await Assert.That(principal.GetDisplayName()).IsEqualTo("Display Name");
    }

    /// <summary>
    /// 验证没有显示名声明时回退到用户名
    /// </summary>
    [Test]
    public async Task GetDisplayName_FallsBackToName()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "login-name")], "test"));

        await Assert.That(principal.GetDisplayName()).IsEqualTo("login-name");
    }

    /// <summary>
    /// 验证未认证主体返回为空
    /// </summary>
    [Test]
    public async Task GetDisplayName_Unauthenticated_ReturnsNull()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FurionDefaults.DisplayNameClaimType, "Display Name")]));

        await Assert.That(principal.GetDisplayName()).IsNull();
    }
}
