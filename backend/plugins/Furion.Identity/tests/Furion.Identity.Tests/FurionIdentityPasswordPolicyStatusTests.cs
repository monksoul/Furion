// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Responses;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份域口令与用户校验失败的状态码测试
/// </summary>
/// <remarks>
/// 校验失败是 400 而不是资源冲突的 409。
/// 字段名随响应体返回。
/// </remarks>
public sealed class FurionIdentityPasswordPolicyStatusTests
{
    /// <summary>
    /// 验证口令策略失败映射为 400 并带字段名
    /// </summary>
    [Test]
    public async Task PasswordPolicyViolation_Returns400WithField()
    {
        var exception = FurionIdentityException.PasswordPolicyViolated("too short");
        var denial = exception.Details as FurionResourceDenial;

        await Assert.That(denial).IsNotNull();
        await Assert.That(denial!.StatusCode).IsEqualTo(400)
            .Because("a password policy violation is a validation failure, not a resource conflict");
        await Assert.That(denial.Field).IsEqualTo("password");
        await Assert.That(exception.Code).IsEqualTo("user.password_policy");
    }

    /// <summary>
    /// 验证用户校验失败映射为 400 并带字段名
    /// </summary>
    [Test]
    public async Task UserValidationFailed_Returns400WithField()
    {
        var exception = FurionIdentityException.UserValidationFailed("invalid username");
        var denial = exception.Details as FurionResourceDenial;

        await Assert.That(denial).IsNotNull();
        await Assert.That(denial!.StatusCode).IsEqualTo(400)
            .Because("a user validator failure is a validation failure, not a resource conflict");
        await Assert.That(denial.Field).IsEqualTo("username");
    }
}
