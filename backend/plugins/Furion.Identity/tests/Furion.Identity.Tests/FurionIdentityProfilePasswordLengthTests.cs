// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Models;
using Furion.Identity.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using System.ComponentModel.DataAnnotations;
using System.Reflection;

namespace Furion.Identity.Tests;

/// <summary>
/// 自助改密请求的口令长度契约测试
/// </summary>
/// <remarks>
/// 改密、重置与创建请求模型与登录入口共用同一长度上限。
/// </remarks>
public sealed class FurionIdentityProfilePasswordLengthTests
{
    /// <summary>
    /// 验证改密请求拒绝超过登录上限的新口令
    /// </summary>
    [Test]
    public async Task ChangePasswordRequest_NewPasswordOverLoginLimit_IsInvalid()
    {
        var modelState = ValidateWithMvc(new ChangePasswordRequest("Valid1!Password", TooLongPassword()));

        await Assert.That(modelState.ErrorCount).IsGreaterThan(0);
        await Assert.That(modelState.Keys.Any(static key => key.Contains(nameof(ChangePasswordRequest.NewPassword), StringComparison.Ordinal))).IsTrue();
    }

    /// <summary>
    /// 验证请求模型经 MVC 模型校验不抛异常
    /// </summary>
    /// <remarks>
    /// 校验特性必须放在记录的主构造参数上。
    /// 放到属性目标上会让 MVC 复杂对象校验抛异常。
    /// </remarks>
    [Test]
    public async Task RequestModels_MvcModelValidation_Succeeds()
    {
        var models = new object[]
        {
            new ChangePasswordRequest("Valid1!Password", "Another1!Password"),
            new ResetPasswordRequest("Another1!Password"),
            new CreateUserRequest("new-user", "New User", null, "Passw0rd!"),
            new CreateRoleRequest("new-role", null),
            new UpdateRoleRequest("updated-role", null),
            new UpdateUserRequest("Updated User", null, true),
            new SetRolePermissionsRequest(["acme.sample.view"])
        };

        Exception? exception = null;
        foreach (var model in models)
        {
            try
            {
                _ = ValidateWithMvc(model);
            }
            catch (Exception ex)
            {
                exception = ex;
                break;
            }
        }

        await Assert.That(exception).IsNull().Because(exception?.ToString() ?? string.Empty);
    }

    /// <summary>
    /// 验证重置请求拒绝超过登录上限的新口令
    /// </summary>
    [Test]
    public async Task ResetPasswordRequest_NewPasswordOverLoginLimit_IsInvalid()
    {
        var modelState = ValidateWithMvc(new ResetPasswordRequest(TooLongPassword()));

        await Assert.That(modelState.ErrorCount).IsGreaterThan(0);
        await Assert.That(modelState.Keys.Any(static key => key.Contains(nameof(ResetPasswordRequest.NewPassword), StringComparison.Ordinal))).IsTrue();
    }

    /// <summary>
    /// 验证请求模型不写死口令最小长度
    /// </summary>
    [Test]
    public async Task RequestModels_DoNotEnforceMinimumLengthBeforePasswordPolicy()
    {
        object[] models =
        [
            new ChangePasswordRequest("Valid1!Password", "abc"),
            new ResetPasswordRequest("abc"),
            new CreateUserRequest("new-user", "New User", null, "abc")
        ];

        foreach (var model in models)
        {
            var modelState = ValidateWithMvc(model);
            await Assert.That(modelState.ErrorCount).IsEqualTo(0)
                .Because("password minimum length belongs to the configured password policy, not request model validation");
        }
    }

    /// <summary>
    /// 验证改密、重置与创建请求模型共用登录口令长度上限
    /// </summary>
    [Test]
    public async Task RequestModels_UseLoginMaximumLength()
    {
        var change = LengthAttributeOf<ChangePasswordRequest>("NewPassword");
        var reset = LengthAttributeOf<ResetPasswordRequest>("NewPassword");
        var create = LengthAttributeOf<CreateUserRequest>("Password");

        await Assert.That(change.MaximumLength).IsEqualTo(FurionIdentityPasswordPolicy.MaximumLength);
        await Assert.That(reset.MaximumLength).IsEqualTo(FurionIdentityPasswordPolicy.MaximumLength);
        await Assert.That(create.MaximumLength).IsEqualTo(FurionIdentityPasswordPolicy.MaximumLength);
    }

    /// <summary>
    /// 构造 MVC 模型校验器并校验模型
    /// </summary>
    /// <param name="model">请求模型</param>
    /// <returns>校验后的模型状态</returns>
    private static ModelStateDictionary ValidateWithMvc(object model)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMvcCore().AddDataAnnotations();
        using var provider = services.BuildServiceProvider();
        var actionContext = new ActionContext(
            new DefaultHttpContext { RequestServices = provider },
            new RouteData(),
            new ActionDescriptor());

        provider.GetRequiredService<IObjectModelValidator>()
            .Validate(actionContext, validationState: null, prefix: string.Empty, model: model);

        return actionContext.ModelState;
    }

    /// <summary>
    /// 构造超过登录上限的口令
    /// </summary>
    /// <returns>129 字符的口令</returns>
    private static string TooLongPassword() =>
        new(Enumerable.Range(0, FurionIdentityPasswordPolicy.MaximumLength + 1)
            .Select(static index => (char)('a' + index % 26))
            .ToArray());

    /// <summary>
    /// 读取请求模型主构造函数参数上的长度特性
    /// </summary>
    /// <typeparam name="TRequest">请求模型类型</typeparam>
    /// <param name="parameterName">构造函数参数名</param>
    /// <returns>长度特性</returns>
    private static StringLengthAttribute LengthAttributeOf<TRequest>(string parameterName)
    {
        var parameter = typeof(TRequest).GetConstructors().Single().GetParameters()
            .Single(candidate => string.Equals(candidate.Name, parameterName, StringComparison.OrdinalIgnoreCase));
        return parameter.GetCustomAttributes<StringLengthAttribute>().Single();
    }
}
