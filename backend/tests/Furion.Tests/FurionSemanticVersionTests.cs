// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;

namespace Furion.Tests;

/// <summary>
/// 语义化版本解析与比较的测试
/// </summary>
/// <remarks>
/// 检查语义化版本的解析、大小比较与相等判断。
/// 构建元数据不参与优先级比较，也不参与相等判断。
/// </remarks>
public sealed class FurionSemanticVersionTests
{
    /// <summary>
    /// 验证合法版本解析成功且往返一致
    /// </summary>
    /// <param name="text">文本</param>
    [Test]
    [Arguments("1.2.3")]
    [Arguments("0.0.0")]
    [Arguments("10.20.30")]
    [Arguments("1.2.3-preview.1")]
    [Arguments("1.2.3-preview.1+build.5")]
    [Arguments("1.2.3+build")]
    [Arguments("1.2.3-rc.1-any-meta")]
    [Arguments("1.2.3-0")]
    [Arguments("1.2.3-ALPHA")]
    [Arguments("1.2.3+build.01")]
    [Arguments("1.2.3-alpha+build-meta")]
    public async Task TryParse_ValidVersions_Succeed(string text)
    {
        await Assert.That(FurionSemanticVersion.TryParse(text, out var version)).IsTrue();
        await Assert.That(version!.ToString()).IsEqualTo(text);
    }

    /// <summary>
    /// 验证非法版本解析失败
    /// </summary>
    /// <param name="text">文本</param>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("1.2")]
    [Arguments("1.2.3.4")]
    [Arguments("01.2.3")]
    [Arguments("1.02.3")]
    [Arguments("1.2.03")]
    [Arguments("1..3")]
    [Arguments("a.b.c")]
    [Arguments("1.a.3")]
    [Arguments("1.2.a")]
    [Arguments("1.2.3-")]
    [Arguments("1.2.3+")]
    [Arguments("1.2.3-a..b")]
    [Arguments("1.2.3-01")]
    [Arguments("1.2.3-α")]
    [Arguments("1.2.3- pre")]
    [Arguments("1.2.3+build..x")]
    [Arguments("-1.2.3")]
    public async Task TryParse_InvalidVersions_Fail(string? text) => await Assert.That(FurionSemanticVersion.TryParse(text, out _)).IsFalse();

    /// <summary>
    /// 验证超出 Int32 上限的核心版本号被拒绝
    /// </summary>
    [Test]
    public async Task Parse_LongCoreNumbers_Rejected()
    {
        await Assert.That(FurionSemanticVersion.TryParse("999999999999999999999.1.1", out _)).IsFalse();
        await Assert.That(() => FurionSemanticVersion.Parse("999999999999999999999.1.1")).ThrowsExactly<FormatException>();
    }

    /// <summary>
    /// 验证解析返回全部组件
    /// </summary>
    [Test]
    public async Task Parse_ValidText_ReturnsAllComponents()
    {
        var version = FurionSemanticVersion.Parse("6.0.0-preview.1+build.7");

        await Assert.That(version.Major).IsEqualTo(6);
        await Assert.That(version.Minor).IsEqualTo(0);
        await Assert.That(version.Patch).IsEqualTo(0);
        await Assert.That(version.Prerelease).IsEqualTo("preview.1");
        await Assert.That(version.Build).IsEqualTo("build.7");
    }

    /// <summary>
    /// 验证解析空文本与非法文本抛异常
    /// </summary>
    [Test]
    public async Task Parse_InvalidText_Throws()
    {
        var exception = (await Assert.That(() => FurionSemanticVersion.Parse(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("text");
        var exception2 = (await Assert.That(() => FurionSemanticVersion.Parse(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("text");
        await Assert.That(() => FurionSemanticVersion.Parse("1.2")).ThrowsExactly<FormatException>();
    }

    /// <summary>
    /// 验证 SemVer 优先级全排序
    /// </summary>
    /// <param name="lesser">较小值</param>
    /// <param name="greater">较大值</param>
    [Test]
    [Arguments("1.0.0-alpha", "1.0.0-alpha.1")]
    [Arguments("1.0.0-alpha.1", "1.0.0-alpha.beta")]
    [Arguments("1.0.0-alpha.beta", "1.0.0-beta")]
    [Arguments("1.0.0-beta", "1.0.0-beta.2")]
    [Arguments("1.0.0-beta.2", "1.0.0-beta.11")]
    [Arguments("1.0.0-beta.11", "1.0.0-rc.1")]
    [Arguments("1.0.0-rc.1", "1.0.0")]
    [Arguments("1.0.0-1", "1.0.0-a")]
    [Arguments("1.0.0", "2.0.0")]
    [Arguments("2.0.0", "2.1.0")]
    [Arguments("2.1.0", "2.1.1")]
    [Arguments("1.0.0+build.1", "1.0.1")]
    public async Task CompareTo_LesserThenGreater(string lesser, string greater)
    {
        var left = FurionSemanticVersion.Parse(lesser);
        var right = FurionSemanticVersion.Parse(greater);

        await Assert.That(left < right).IsTrue();
        await Assert.That(left <= right).IsTrue();
        await Assert.That(left > right).IsFalse();
        await Assert.That(left >= right).IsFalse();
        await Assert.That(right > left).IsTrue();
        await Assert.That(right >= left).IsTrue();
        await Assert.That(right < left).IsFalse();
        await Assert.That(right <= left).IsFalse();
    }

    /// <summary>
    /// 验证构建元数据不参与优先级，也不参与相等
    /// </summary>
    [Test]
    public async Task CompareTo_BuildMetadataIgnoredForPrecedenceAndEquality()
    {
        var withBuild = FurionSemanticVersion.Parse("1.0.0+build.1");
        var plain = FurionSemanticVersion.Parse("1.0.0");

        await Assert.That(withBuild.CompareTo(plain)).IsEqualTo(0);
        await Assert.That(withBuild.Equals(plain)).IsTrue();
        await Assert.That(withBuild == plain).IsTrue();
        await Assert.That(plain.GetHashCode()).IsEqualTo(withBuild.GetHashCode());
    }

    /// <summary>
    /// 验证相等语义覆盖全部组件与运算符
    /// </summary>
    [Test]
    public async Task Equality_CoversEveryComponent()
    {
        var reference = FurionSemanticVersion.Parse("1.2.3-preview.1+build");
        await Assert.That(reference.Equals(FurionSemanticVersion.Parse("1.2.3-preview.1+build"))).IsTrue();
        await Assert.That(FurionSemanticVersion.Parse("1.2.3-preview.1+build").GetHashCode()).IsEqualTo(reference.GetHashCode());
        await Assert.That(reference == FurionSemanticVersion.Parse("1.2.3-preview.1+build")).IsTrue();
        await Assert.That(reference.Equals(null)).IsFalse();
        await Assert.That(reference!.Equals("text")).IsFalse();
        await Assert.That(reference.Equals(FurionSemanticVersion.Parse("2.2.3-preview.1+build"))).IsFalse();
        await Assert.That(reference.Equals(FurionSemanticVersion.Parse("1.3.3-preview.1+build"))).IsFalse();
        await Assert.That(reference.Equals(FurionSemanticVersion.Parse("1.2.4-preview.1+build"))).IsFalse();
        await Assert.That(reference.Equals(FurionSemanticVersion.Parse("1.2.3-preview.2+build"))).IsFalse();
        await Assert.That(reference.Equals(FurionSemanticVersion.Parse("1.2.3-preview.1+other"))).IsTrue();
        await Assert.That(reference != FurionSemanticVersion.Parse("2.0.0")).IsTrue();
        await Assert.That(reference).IsNotNull();
        await Assert.That(reference!.CompareTo(null)).IsEqualTo(1);
    }
}
