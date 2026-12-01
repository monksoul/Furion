// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 验证插件依赖声明解析的单元测试
/// </summary>
/// <remarks>
/// 覆盖纯标识、最低版本、最高版本和区间四种声明写法。
/// 空引用、空白文本、非法标识与非法版本都要求抛出参数异常。
/// </remarks>
public sealed class FurionPluginDependencyTests
{
    /// <summary>
    /// 验证纯标识声明解析
    /// </summary>
    [Test]
    public async Task Parse_PlainId_ReturnsDependencyWithoutVersion()
    {
        var dependency = FurionPluginDependency.Parse("furion-sqlite");

        await Assert.That(dependency.Id).IsEqualTo("furion-sqlite");
        await Assert.That(dependency.MinimumVersion).IsNull();
    }

    /// <summary>
    /// 验证带版本约束声明解析
    /// </summary>
    [Test]
    public async Task Parse_WithVersion_ReturnsMinimumVersion()
    {
        var dependency = FurionPluginDependency.Parse("furion-sqlite>=1.2.3");

        await Assert.That(dependency.Id).IsEqualTo("furion-sqlite");
        await Assert.That(dependency.MinimumVersion).IsEqualTo(FurionSemanticVersion.Parse("1.2.3"));
    }

    /// <summary>
    /// 验证空引用抛出参数空异常
    /// </summary>
    [Test]
    public async Task Parse_NullSpec_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => FurionPluginDependency.Parse(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("spec");
    }

    /// <summary>
    /// 验证空白声明抛出参数异常
    /// </summary>
    /// <param name="spec">依赖声明文本</param>
    [Test]
    [Arguments("")]
    [Arguments("   ")]
    public async Task Parse_BlankSpec_ThrowsArgumentException(string spec)
    {
        var exception = (await Assert.That(() => FurionPluginDependency.Parse(spec)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("spec");
    }

    /// <summary>
    /// 验证非法标识抛出参数异常
    /// </summary>
    /// <param name="spec">依赖声明文本</param>
    [Test]
    [Arguments("Furion")]
    [Arguments("furion_data")]
    public async Task Parse_InvalidId_ThrowsArgumentException(string spec)
    {
        var exception = (await Assert.That(() => FurionPluginDependency.Parse(spec)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("id");
    }

    /// <summary>
    /// 验证非法版本抛出参数异常
    /// </summary>
    /// <param name="spec">依赖声明文本</param>
    [Test]
    [Arguments("furion-sqlite>=")]
    [Arguments("furion-sqlite>=abc")]
    [Arguments("furion-sqlite>=1.0.0.0.0")]
    public async Task Parse_InvalidVersion_ThrowsArgumentException(string spec)
    {
        var exception = (await Assert.That(() => FurionPluginDependency.Parse(spec)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("spec");
    }

    /// <summary>
    /// 验证无版本约束时任意版本均满足
    /// </summary>
    [Test]
    public async Task IsSatisfiedBy_NoMinimum_ReturnsTrue()
    {
        var dependency = FurionPluginDependency.Parse("furion-sqlite");

        await Assert.That(dependency.IsSatisfiedBy(null)).IsTrue();
        await Assert.That(dependency.IsSatisfiedBy(FurionSemanticVersion.Parse("0.1.0"))).IsTrue();
    }

    /// <summary>
    /// 验证最低版本约束的版本比较
    /// </summary>
    [Test]
    public async Task IsSatisfiedBy_WithMinimum_ComparesVersions()
    {
        var dependency = FurionPluginDependency.Parse("furion-sqlite>=2.0.0");

        await Assert.That(dependency.IsSatisfiedBy(null)).IsFalse();
        await Assert.That(dependency.IsSatisfiedBy(FurionSemanticVersion.Parse("1.9.9"))).IsFalse();
        await Assert.That(dependency.IsSatisfiedBy(FurionSemanticVersion.Parse("2.0.0"))).IsTrue();
        await Assert.That(dependency.IsSatisfiedBy(FurionSemanticVersion.Parse("3.0.0"))).IsTrue();
    }

    /// <summary>
    /// 验证规范化输出
    /// </summary>
    [Test]
    public async Task ToString_ReturnsNormalizedSpec()
    {
        await Assert.That(FurionPluginDependency.Parse("furion-sqlite").ToString()).IsEqualTo("furion-sqlite");
        await Assert.That(FurionPluginDependency.Parse("furion-sqlite>=1.0.0").ToString()).IsEqualTo("furion-sqlite>=1.0.0");
    }

    /// <summary>
    /// 验证最高版本与区间声明解析
    /// </summary>
    [Test]
    public async Task Parse_RangeSpecs_ReturnsMinimumAndMaximum()
    {
        var maximumOnly = FurionPluginDependency.Parse("furion-sqlite<2.0.0");
        var range = FurionPluginDependency.Parse("furion-sqlite>=1.0.0<2.0.0");

        await Assert.That(maximumOnly.MinimumVersion).IsNull();
        await Assert.That(maximumOnly.MaximumVersion).IsEqualTo(FurionSemanticVersion.Parse("2.0.0"));
        await Assert.That(range.MinimumVersion).IsEqualTo(FurionSemanticVersion.Parse("1.0.0"));
        await Assert.That(range.MaximumVersion).IsEqualTo(FurionSemanticVersion.Parse("2.0.0"));
    }

    /// <summary>
    /// 验证非法区间抛出参数异常
    /// </summary>
    /// <param name="spec">依赖声明文本</param>
    [Test]
    [Arguments("furion-sqlite<abc")]
    [Arguments("furion-sqlite<")]
    [Arguments("furion-sqlite>=abc<2.0.0")]
    [Arguments("furion-sqlite>=2.0.0<1.0.0")]
    [Arguments("furion-sqlite>=2.0.0<2.0.0")]
    public async Task Parse_InvalidRange_ThrowsArgumentException(string spec)
    {
        var exception = (await Assert.That(() => FurionPluginDependency.Parse(spec)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("spec");
    }

    /// <summary>
    /// 验证预发布版本约束按语义版本比较
    /// </summary>
    [Test]
    public async Task Parse_PrereleaseRange_ComparesWithSemanticPrecedence()
    {
        var dependency = FurionPluginDependency.Parse("furion>=6.0.0-preview.1<7.0.0");

        await Assert.That(dependency.MinimumVersion).IsEqualTo(FurionSemanticVersion.Parse("6.0.0-preview.1"));
        await Assert.That(dependency.MaximumVersion).IsEqualTo(FurionSemanticVersion.Parse("7.0.0"));
        await Assert.That(dependency.IsSatisfiedBy(FurionSemanticVersion.Parse("6.0.0-preview.1"))).IsTrue();
        await Assert.That(dependency.IsSatisfiedBy(FurionSemanticVersion.Parse("6.0.0-preview.0"))).IsFalse();
        await Assert.That(dependency.IsSatisfiedBy(FurionSemanticVersion.Parse("6.0.0"))).IsTrue();
        await Assert.That(dependency.IsSatisfiedBy(FurionSemanticVersion.Parse("7.0.0"))).IsFalse();
    }

    /// <summary>
    /// 验证最高版本与区间的版本比较
    /// </summary>
    [Test]
    public async Task IsSatisfiedBy_WithMaximum_ComparesUpperBound()
    {
        var maximumOnly = FurionPluginDependency.Parse("furion-sqlite<2.0.0");
        var range = FurionPluginDependency.Parse("furion-sqlite>=1.0.0<2.0.0");

        await Assert.That(maximumOnly.IsSatisfiedBy(null)).IsFalse();
        await Assert.That(maximumOnly.IsSatisfiedBy(FurionSemanticVersion.Parse("1.9.9"))).IsTrue();
        await Assert.That(maximumOnly.IsSatisfiedBy(FurionSemanticVersion.Parse("2.0.0"))).IsFalse();
        await Assert.That(range.IsSatisfiedBy(FurionSemanticVersion.Parse("0.9.9"))).IsFalse();
        await Assert.That(range.IsSatisfiedBy(FurionSemanticVersion.Parse("1.5.0"))).IsTrue();
        await Assert.That(range.IsSatisfiedBy(FurionSemanticVersion.Parse("2.0.0"))).IsFalse();
    }

    /// <summary>
    /// 验证规范化输出与约束描述
    /// </summary>
    [Test]
    public async Task ToStringAndConstraintDescription_ReturnNormalizedText()
    {
        await Assert.That(FurionPluginDependency.Parse("furion-sqlite").ToString()).IsEqualTo("furion-sqlite");
        await Assert.That(FurionPluginDependency.Parse("furion-sqlite>=1.0.0").ToString()).IsEqualTo("furion-sqlite>=1.0.0");
        await Assert.That(FurionPluginDependency.Parse("furion-sqlite<2.0.0").ToString()).IsEqualTo("furion-sqlite<2.0.0");
        await Assert.That(FurionPluginDependency.Parse("furion-sqlite>=1.0.0<2.0.0").ToString()).IsEqualTo("furion-sqlite>=1.0.0<2.0.0");

        await Assert.That(FurionPluginDependency.Parse("furion-sqlite").ConstraintDescription).IsEqualTo("any version");
        await Assert.That(FurionPluginDependency.Parse("furion-sqlite>=1.0.0").ConstraintDescription).IsEqualTo(">=1.0.0");
        await Assert.That(FurionPluginDependency.Parse("furion-sqlite<2.0.0").ConstraintDescription).IsEqualTo("<2.0.0");
        await Assert.That(FurionPluginDependency.Parse("furion-sqlite>=1.0.0<2.0.0").ConstraintDescription).IsEqualTo(">=1.0.0 <2.0.0");
    }

    /// <summary>
    /// 验证参数属性顺序不同的依赖相等且哈希一致
    /// </summary>
    [Test]
    public async Task EqualOptionsWithDifferentPropertyOrder_HaveSameHashCode()
    {
        using var firstDocument = JsonDocument.Parse("""{"alpha":1,"beta":{"x":2,"y":3}}""");
        using var secondDocument = JsonDocument.Parse("""{"beta":{"y":3,"x":2},"alpha":1}""");
        var first = new FurionPluginDependency { Id = "demo", IsObjectForm = true, Options = firstDocument.RootElement.Clone() };
        var second = new FurionPluginDependency { Id = "demo", IsObjectForm = true, Options = secondDocument.RootElement.Clone() };

        await Assert.That(first.Equals(second)).IsTrue();
        await Assert.That(first.GetHashCode()).IsEqualTo(second.GetHashCode());
        var set = new HashSet<FurionPluginDependency> { first };
        await Assert.That(set.Contains(second)).IsTrue();
    }
}
