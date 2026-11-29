// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// Furion.Tests 并行声明口径的测试
/// </summary>
/// <remarks>
/// TUnit 的 NotInParallelAttribute 是 IScopedAttribute，每个 ScopeType 只保留一个实例。
/// 类上再声明带键属性会替换程序集级"与所有用例互斥"的声明，使依赖进程级静态状态的用例重新并行。
/// 程序集级只声明一次，类上不声明。
/// </remarks>
public sealed class FurionTestsParallelDeclarationsTests
{
    /// <summary>
    /// 程序集级声明唯一，类级声明为零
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
