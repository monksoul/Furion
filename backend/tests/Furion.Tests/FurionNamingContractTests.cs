// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 公开 API 命名契约测试
/// </summary>
/// <remarks>
/// 公开类型名不得带含糊后缀，公开属性名不得为 <c>Data</c> 或 <c>Info</c>。
/// 公开时间属性必须以 <c>Utc</c> 结尾。
/// </remarks>
public sealed class FurionNamingContractTests
{
    /// <summary>
    /// 验证公开类型名、属性名与时间属性命名合规
    /// </summary>
    [Test]
    public async Task PublicApi_DoesNotUseForbiddenNames()
    {
        var forbiddenSuffixes = new[]
        {
            "Info", "Data", "Base", "Engine", "Item", "Object", "Value", "Flag", "Temp", "Misc",
            "Common", "Helper", "Manager", "Util", "Impl", "Facade", "View"
        };
        var assemblies = new[]
        {
            typeof(FurionOptions).Assembly,
            typeof(FurionApp).Assembly,
            typeof(FurionInstallOptions).Assembly
        }.Distinct();
        var violations = new List<string>();

        foreach (var assembly in assemblies)
        {
            foreach (var type in assembly.GetExportedTypes())
            {
                var typeName = type.Name.Split('`')[0];
                if (forbiddenSuffixes.Any(suffix => typeName.EndsWith(suffix, StringComparison.Ordinal)))
                {
                    violations.Add($"{type.FullName}: type suffix");
                }

                foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
                {
                    if (property.Name is "Data" or "Info")
                    {
                        violations.Add($"{type.FullName}.{property.Name}: ambiguous member");
                    }

                    if (property.PropertyType == typeof(DateTime) || property.PropertyType == typeof(DateTimeOffset))
                    {
                        if (!property.Name.EndsWith("Utc", StringComparison.Ordinal))
                        {
                            violations.Add($"{type.FullName}.{property.Name}: DateTime property must end with Utc");
                        }
                    }
                }
            }
        }

        await Assert.That(violations).IsEmpty().Because(string.Join(Environment.NewLine, violations));
    }
}
