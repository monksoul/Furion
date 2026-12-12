// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace Furion.Tests;

/// <summary>
/// 权限声明特性的授权元数据契约
/// </summary>
public sealed class FurionPermissionAttributeContractTests
{
    /// <summary>
    /// 验证特性自带 Furion 策略授权元数据
    /// </summary>
    [Test]
    public async Task RequiresFurionPolicyThroughNativeAuthorizeData()
    {
        var attribute = new FurionPermissionAttribute("plugins.view", "查看插件");

        IAuthorizeData authorizeData = attribute;
        await Assert.That(authorizeData.Policy).IsEqualTo(FurionDefaults.FurionPolicyName);
        await Assert.That(authorizeData.Roles).IsNull();
        await Assert.That(authorizeData.AuthenticationSchemes).IsNull();
    }

    /// <summary>
    /// 权限短码、展示名与说明保持公开
    /// </summary>
    [Test]
    public async Task PermissionAndDisplayName_AreExposed()
    {
        var attribute = new FurionPermissionAttribute("plugins.view", "查看插件") { Description = "插件管理" };

        await Assert.That(attribute.Permission).IsEqualTo("plugins.view");
        await Assert.That(attribute.DisplayName).IsEqualTo("查看插件");
        await Assert.That(attribute.Description).IsEqualTo("插件管理");
    }

    /// <summary>
    /// 空权限短码被拒绝
    /// </summary>
    [Test]
    public async Task EmptyPermission_IsRejected() =>
        await Assert.That(() => new FurionPermissionAttribute(" ")).ThrowsExactly<ArgumentException>();
}
