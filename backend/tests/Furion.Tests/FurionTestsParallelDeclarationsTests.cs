// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// Furion.Tests 并行声明口径
/// </summary>
/// <remarks>
/// 每个作用域只保留一个 <c>NotInParallelAttribute</c> 实例。
/// 类上声明带键属性会替换程序集级声明。
/// 程序集级只声明一次，类上不声明。
/// </remarks>
public sealed class FurionTestsParallelDeclarationsTests
{
    /// <summary>
    /// 验证程序集级声明唯一且类级声明为零
    /// </summary>
    [Test]
    public async Task NotInParallel_DeclaredOnlyAtAssemblyLevel()
    {
        var assembly = typeof(FurionTestsParallelDeclarationsTests).Assembly;

        var assemblyDeclarations = assembly.GetCustomAttributesData()
            .Count(static attribute => attribute.AttributeType.Name == "NotInParallelAttribute");
        await Assert.That(assemblyDeclarations).IsEqualTo(1)
            .Because("the assembly-level declaration is the only place that serializes the whole suite.");

        var classDeclarations = assembly.GetTypes()
            .Where(static type => type.GetCustomAttributesData().Any(static attribute => attribute.AttributeType.Name == "NotInParallelAttribute"))
            .Select(static type => type.FullName)
            .ToArray();
        await Assert.That(classDeclarations).IsEmpty()
            .Because("a scoped NotInParallel on a type replaces the assembly-level declaration for that scope.");
    }
}
