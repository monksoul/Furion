// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Security;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份域认证方式的登录请求体声明
/// </summary>
/// <remarks>
/// 接口文档按声明的类型生成登录请求体结构，字段必须与直接登录入口一致。
/// </remarks>
public sealed class FurionIdentityAuthenticationSchemeTests
{
    /// <summary>
    /// 验证登录请求体类型声明了用户名与口令两个字段
    /// </summary>
    [Test]
    public async Task LoginRequestType_DeclaresUserNameAndPassword()
    {
        var requestType = FurionIdentityAuthenticationScheme.LoginRequestBodyType;

        await Assert.That(requestType).IsNotNull();
        await Assert.That(requestType.GetProperties()).Contains(static property => property.Name == "Username");
        await Assert.That(requestType.GetProperties()).Contains(static property => property.Name == "Password");
    }
}
