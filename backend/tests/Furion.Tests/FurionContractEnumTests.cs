// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity;
using Furion.Plugins.Dependency;
using Furion.Plugins.Residue;

namespace Furion.Tests;

/// <summary>
/// 公开契约枚举的零值约定测试
/// </summary>
/// <remarks>
/// 公开枚举的零值是缺省值。
/// 缺省值不得表示「成功」「干净」「允许」这类肯定状态。
/// 例外必须逐个登记并写明原因。
/// </remarks>
public sealed class FurionContractEnumTests
{
    /// <summary>
    /// 零值不是 Unknown 的公开枚举成员，逐项登记
    /// </summary>
    /// <remarks>
    /// 这些成员是登记过的例外。
    /// </remarks>
    private static readonly string[] s_exemptEnums =
    [
        "Furion.Plugins.Packaging.FurionPackageTrustPolicy (no zero member)"
    ];

    /// <summary>
    /// 验证公开枚举的零值成员是 Unknown，例外与登记表一致
    /// </summary>
    [Test]
    public async Task PublicEnums_DefaultZero_IsUnknown()
    {
        var violations = new List<string>();
        foreach (var enumType in PublicEnumTypes())
        {
            var zeroMember = Enum.GetValues(enumType)
                .Cast<object>()
                .Select(value => (Value: value, Name: Enum.GetName(enumType, value)))
                .FirstOrDefault(static pair => Convert.ToInt64(pair.Value) == 0);

            if (zeroMember.Name is null)
            {
                violations.Add(enumType.FullName + " (no zero member)");
                continue;
            }

            if (!string.Equals(zeroMember.Name, "Unknown", StringComparison.Ordinal))
            {
                violations.Add(enumType.FullName + "." + zeroMember.Name);
            }
        }

        await Assert.That(violations).IsEquivalentTo(s_exemptEnums, CollectionOrdering.Matching)
            .Because("every public enum must use Unknown as its zero value unless the exception is registered in this test");
    }

    /// <summary>
    /// 收集契约包里全部公开枚举类型
    /// </summary>
    /// <returns>去重后的公开枚举类型</returns>
    private static IEnumerable<Type> PublicEnumTypes() =>
        new[]
        {
            typeof(FurionSemanticVersion).Assembly,
            typeof(FurionPluginResidueProbeStatus).Assembly,
            typeof(FurionAuthAuditOutcome).Assembly
        }
        .SelectMany(static assembly => assembly.GetExportedTypes())
        .Where(static type => type.IsEnum)
        .Distinct()
        .OrderBy(static type => type.FullName, StringComparer.Ordinal);
}
