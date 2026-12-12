// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Authorization;

namespace Furion.Tests;

/// <summary>
/// 公开契约面的边界测试
/// </summary>
/// <remarks>
/// 原生授权工具要能看到权限声明，进程内链接标记协议不进入公开契约。
/// </remarks>
public sealed class FurionContractSurfaceTests
{
    /// <summary>
    /// 验证权限声明实现原生授权元数据接口
    /// </summary>
    [Test]
    public async Task PermissionAttribute_ExposesAuthorizeData()
    {
        var attribute = new FurionPermissionAttribute("jobs.view", "View jobs");

        await Assert.That(attribute).IsAssignableTo<IAuthorizeData>()
            .Because("native authorization and API tooling discover authorization through IAuthorizeData.");
        var authorizeData = (IAuthorizeData)attribute;
        await Assert.That(authorizeData.Policy).IsEqualTo(FurionDefaults.FurionPolicyName);
        await Assert.That(authorizeData.Roles).IsNull();
        await Assert.That(authorizeData.AuthenticationSchemes).IsNull();
        await Assert.That(attribute.Permission).IsEqualTo("jobs.view");
    }

    /// <summary>
    /// 验证链接边界标记前缀不是公开契约
    /// </summary>
    [Test]
    public async Task LinkBoundary_MarkersAreNotPublicContract()
    {
        var publicFields = typeof(FurionLinkBoundary).GetFields(BindingFlags.Public | BindingFlags.Static);

        await Assert.That(publicFields).DoesNotContain(static field => field.Name is "HostRootScheme" or "PluginScheme")
            .Because("the process-internal marker protocol must stay out of the public contract.");
        await Assert.That(FurionLinkBoundary.HostRoot("/health")).StartsWith(FurionLinkBoundary.HostRootScheme);
        await Assert.That(FurionLinkBoundary.Plugin("demo", "/users")).StartsWith(FurionLinkBoundary.PluginScheme);
    }
}
