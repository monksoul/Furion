// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using System.Runtime.CompilerServices;

namespace Furion.Tests;

/// <summary>
/// 公开权限码/错误码组合入口测试
/// </summary>
/// <remarks>
/// 第三方插件只引用 Furion.Abstractions 也要能按同一规则组合完整码，不能被迫自写平行规则。
/// </remarks>
public sealed class FurionPermissionQualificationTests
{
    /// <summary>
    /// 验证第三方插件可经公开 API 组合权限码
    /// </summary>
    [Test]
    public async Task ThirdPartyPlugin_CanQualifyPermissionCode()
    {
        await Assert.That(FurionPluginCodeQualifier.Qualify("acme-orders", "orders.read")).IsEqualTo("acme-orders.orders.read");
        await Assert.That(FurionPluginCodeQualifier.Qualify("acme-orders", "acme-orders.orders.read")).IsEqualTo("acme-orders.orders.read");
        await Assert.That(FurionPluginCodeQualifier.Qualify("acme-orders", "entry_missing")).IsEqualTo("acme-orders.entry_missing");
        await Assert.That(FurionPluginCodeQualifier.Qualify(null, "host.read")).IsEqualTo("host.read");
        await Assert.That(() => FurionPluginCodeQualifier.Qualify("acme-orders", " ")).ThrowsExactly<ArgumentException>();
    }
}

/// <summary>
/// 公开面命名空间与可见性测试
/// </summary>
/// <remarks>
/// 命名空间不得跨程序集拆分。
/// internal 类型的成员不得再标 public 制造无效可见性。
/// </remarks>
public sealed class FurionPublicSurfaceTests
{
    /// <summary>
    /// 验证 <c>Furion.Hosting</c> 命名空间不跨程序集拆分
    /// </summary>
    [Test]
    public async Task NamespacesAreNotSplitAcrossAssemblies()
    {
        var abstractions = typeof(FurionOptions).Assembly;
        var split = abstractions.GetExportedTypes()
            .Where(static type => type.Namespace == "Furion.Hosting")
            .Select(static type => type.FullName)
            .ToArray();

        await Assert.That(split).IsEmpty().Because(string.Join(Environment.NewLine, split));
        await Assert.That(typeof(FurionHostRestartingEvent).Namespace).IsEqualTo("Furion.Events");
        await Assert.That(typeof(FurionHostRestartingEvent).Assembly).IsEqualTo(abstractions);
    }
}

/// <summary>
/// internal 类型成员可见性测试
/// </summary>
public sealed class FurionVisibilityTests
{
    /// <summary>
    /// 验证 internal 类型不暴露 public 成员
    /// </summary>
    /// <remarks>
    /// 唯一例外是覆写外部基类的成员，覆写不能收窄可见性。
    /// </remarks>
    [Test]
    public async Task InternalTypes_HaveNoPublicMembers()
    {
        var violations = new List<string>();
        foreach (var type in typeof(FurionOptions).Assembly.GetTypes())
        {
            if (type.IsPublic || type.IsNestedPublic || type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false) || type.Name.Contains('<'))
            {
                continue;
            }

            foreach (var member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (member is ConstructorInfo)
                {
                    continue;
                }

                if (member is PropertyInfo property && property.GetMethod is not null && property.GetMethod.GetBaseDefinition().DeclaringType != type)
                {
                    continue;
                }

                if (member is MethodInfo method && (method.GetBaseDefinition().DeclaringType != type || method.IsSpecialName))
                {
                    continue;
                }

                if (member.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false))
                {
                    continue;
                }

                violations.Add($"{type.FullName}.{member.Name}");
            }
        }

        await Assert.That(violations).IsEmpty().Because(string.Join(Environment.NewLine, violations));
    }
}
