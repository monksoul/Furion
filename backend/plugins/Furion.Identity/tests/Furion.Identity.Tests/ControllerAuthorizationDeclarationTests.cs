// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Controllers;
using Furion.Mvc;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Authorization;
using System.Reflection;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份插件控制器授权声明的检查
/// </summary>
/// <remarks>
/// 反射扫描全部控制器动作。
/// 每个动作在类级或动作级必须显式声明权限或显式允许匿名。
/// 两者都没有就判失败。
/// </remarks>
public sealed class ControllerAuthorizationDeclarationTests
{
    /// <summary>
    /// 每个控制器动作都有显式授权声明或显式 AllowAnonymous
    /// </summary>
    [Test]
    public async Task EveryControllerAction_HasExplicitAuthorizationDeclaration()
    {
        var assembly = typeof(UsersController).Assembly;
        var controllers = assembly.GetTypes()
            .Where(static type => type is { IsClass: true, IsAbstract: false, IsPublic: true })
            .Where(static type => type.Name.EndsWith("Controller", StringComparison.Ordinal) || type.GetCustomAttribute<FurionControllerAttribute>() is not null)
            .ToList();

        await Assert.That(controllers).IsNotEmpty();
        foreach (var controller in controllers)
        {
            var typeDeclared = HasExplicitDeclaration(controller);
            var actions = controller
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(static method => !method.IsSpecialName)
                .ToList();

            await Assert.That(actions).IsNotEmpty();
            foreach (var action in actions)
            {
                await Assert.That(typeDeclared || HasExplicitDeclaration(action)).IsTrue().Because($"{controller.FullName}.{action.Name} lacks an explicit authorization declaration.");
            }
        }
    }

    /// <summary>
    /// 判定成员是否声明了显式授权或显式匿名
    /// </summary>
    /// <param name="member">类或动作成员</param>
    /// <returns>有任一显式声明时为真</returns>
    private static bool HasExplicitDeclaration(MemberInfo member) =>
        member.GetCustomAttribute<FurionPermissionAttribute>() is not null
        || member.GetCustomAttribute<AuthorizeAttribute>() is not null
        || member.GetCustomAttribute<AllowAnonymousAttribute>() is not null;
}
