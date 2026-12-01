// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;

namespace Furion.Tests;

/// <summary>
/// 语义化版本的分支覆盖测试
/// </summary>
/// <remarks>
/// 覆盖空值比较、标识符比较、前导零规则、逐字段相等与哈希一致性。
/// 用例只断言语义化版本 2.0 的既定规则，不涉及包管理解析。
/// </remarks>
public sealed class FurionSemanticVersionBranchTests
{
    /// <summary>
    /// 验证与空值比较时本版本更大
    /// </summary>
    [Test]
    public async Task CompareTo_Null_ReturnsPositive()
    {
        var version = FurionSemanticVersion.Parse("1.2.3");

        await Assert.That(version.CompareTo(null)).IsEqualTo(1);
        await Assert.That(version.Equals(null)).IsFalse();
        await Assert.That(version).IsNotNull();
    }

    /// <summary>
    /// 验证正式版本的比较由核心版本号决定
    /// </summary>
    /// <param name="left">左版本</param>
    /// <param name="right">右版本</param>
    /// <param name="expected">期望的比较符号，取 negative/zero/positive</param>
    [Test]
    [Arguments("1.2.3", "1.2.3", "zero")]
    [Arguments("1.0.0", "2.0.0", "negative")]
    [Arguments("2.0.0", "2.1.0", "negative")]
    [Arguments("2.1.0", "2.1.1", "negative")]
    [Arguments("3.0.0", "2.9.9", "positive")]
    public async Task CompareTo_CoreNumbers_OrderedByImportance(string left, string right, string expected)
    {
        var comparison = FurionSemanticVersion.Parse(left).CompareTo(FurionSemanticVersion.Parse(right));

        await Assert.That(comparison switch { < 0 => "negative", 0 => "zero", _ => "positive" }).IsEqualTo(expected);
    }

    /// <summary>
    /// 验证数字标识符优先级低于非数字标识符
    /// </summary>
    [Test]
    public async Task CompareTo_NumericIdentifier_LowerThanAlphanumeric()
    {
        var numeric = FurionSemanticVersion.Parse("1.0.0-1");
        var alphanumeric = FurionSemanticVersion.Parse("1.0.0-a");

        await Assert.That(numeric < alphanumeric).IsTrue();
    }

    /// <summary>
    /// 验证超出 Int32 上限的数字标识符按数值比较
    /// </summary>
    /// <param name="left">左版本</param>
    /// <param name="right">右版本</param>
    /// <param name="expected">期望的比较符号，取 negative/positive</param>
    [Test]
    [Arguments("1.0.0-2", "1.0.0-10", "negative")]
    [Arguments("1.0.0-99999999999999999999", "1.0.0-100000000000000000000", "negative")]
    [Arguments("1.0.0-100000000000000000000", "1.0.0-99999999999999999999", "positive")]
    public async Task CompareTo_LongNumericIdentifiers_CompareByNumericValue(string left, string right, string expected)
    {
        var comparison = FurionSemanticVersion.Parse(left).CompareTo(FurionSemanticVersion.Parse(right));

        await Assert.That(comparison switch { < 0 => "negative", 0 => "zero", _ => "positive" }).IsEqualTo(expected);
    }

    /// <summary>
    /// 验证标识符数量少的一方优先级更低
    /// </summary>
    [Test]
    public async Task CompareTo_FewerIdentifiers_IsLower()
    {
        var shorter = FurionSemanticVersion.Parse("1.0.0-alpha");
        var longer = FurionSemanticVersion.Parse("1.0.0-alpha.1");

        await Assert.That(shorter < longer).IsTrue();
        await Assert.That(longer > shorter).IsTrue();
        await Assert.That(shorter <= longer).IsTrue();
        await Assert.That(longer >= shorter).IsTrue();
        await Assert.That(shorter != longer).IsTrue();
    }

    /// <summary>
    /// 验证标识符按字符顺序比较
    /// </summary>
    [Test]
    public async Task CompareTo_AlphanumericIdentifiers_CompareOrdinal()
    {
        var alpha = FurionSemanticVersion.Parse("1.0.0-alpha");
        var beta = FurionSemanticVersion.Parse("1.0.0-beta");

        await Assert.That(alpha < beta).IsTrue();
    }

    /// <summary>
    /// 验证构建元数据不参与优先级比较、相等判断与哈希
    /// </summary>
    [Test]
    public async Task BuildMetadata_IgnoredForPrecedenceAndEquality()
    {
        var withBuild = FurionSemanticVersion.Parse("1.0.0+build.1");
        var withoutBuild = FurionSemanticVersion.Parse("1.0.0");

        await Assert.That(withBuild.CompareTo(withoutBuild)).IsEqualTo(0);
        await Assert.That(withBuild == withoutBuild).IsTrue();
        await Assert.That(withoutBuild.GetHashCode()).IsEqualTo(withBuild.GetHashCode());
    }

    /// <summary>
    /// 验证核心版本或预发布标识不同时判为不相等
    /// </summary>
    /// <param name="left">左版本</param>
    /// <param name="right">右版本</param>
    [Test]
    [Arguments("1.0.0", "2.0.0")]
    [Arguments("1.1.0", "1.2.0")]
    [Arguments("1.1.1", "1.1.2")]
    [Arguments("1.1.1-alpha", "1.1.1-beta")]
    public async Task Equals_AnyComponentDiffers_ReturnsFalse(string left, string right)
        => await Assert.That(FurionSemanticVersion.Parse(right)).IsNotEqualTo(FurionSemanticVersion.Parse(left));

    /// <summary>
    /// 验证相同字段的两个版本相等且哈希一致
    /// </summary>
    [Test]
    public async Task Equals_SameFields_AreEqualAndShareHash()
    {
        var first = FurionSemanticVersion.Parse("1.2.3-rc.1+build.9");
        var second = FurionSemanticVersion.Parse("1.2.3-rc.1+build.9");

        await Assert.That(first == second).IsTrue();
        await Assert.That(second.GetHashCode()).IsEqualTo(first.GetHashCode());
        await Assert.That(second.ToString()).IsEqualTo(first.ToString());
    }

    /// <summary>
    /// 验证预发布标识符前导零被拒而构建元数据前导零放行
    /// </summary>
    /// <param name="text">版本文本</param>
    /// <param name="expected">是否可解析</param>
    [Test]
    [Arguments("1.2.3-0", true)]
    [Arguments("1.2.3-00", false)]
    [Arguments("1.2.3-0a", true)]
    [Arguments("1.2.3-a0", true)]
    [Arguments("1.2.3+build.01", true)]
    [Arguments("1.2.3-01a", true)]
    public async Task TryParse_LeadingZeroRules(string text, bool expected)
        => await Assert.That(FurionSemanticVersion.TryParse(text, out _)).IsEqualTo(expected);

    /// <summary>
    /// 验证核心版本段拒绝前导零与空段
    /// </summary>
    /// <param name="text">版本文本</param>
    [Test]
    [Arguments("00.1.1")]
    [Arguments("1.00.1")]
    [Arguments("1.1.00")]
    [Arguments("1.1.")]
    public async Task TryParse_InvalidCoreNumbers_Rejected(string text)
        => await Assert.That(FurionSemanticVersion.TryParse(text, out var version) || version is not null).IsFalse();

    /// <summary>
    /// 验证标识符允许连字符与大小写字母
    /// </summary>
    [Test]
    public async Task TryParse_IdentifierCharacters_AllowHyphenAndCase()
    {
        await Assert.That(FurionSemanticVersion.TryParse("1.2.3-rc-1", out _)).IsTrue();
        await Assert.That(FurionSemanticVersion.TryParse("1.2.3-RC", out _)).IsTrue();
        await Assert.That(FurionSemanticVersion.TryParse("1.2.3-a.b.c", out _)).IsTrue();
        await Assert.That(FurionSemanticVersion.TryParse("1.2.3-a_b", out _)).IsFalse();
        await Assert.That(FurionSemanticVersion.TryParse("1.2.3-a b", out _)).IsFalse();
    }

    /// <summary>
    /// 验证空文本解析失败且不产生版本实例
    /// </summary>
    [Test]
    public async Task TryParse_BlankText_ReturnsFalseWithoutVersion()
    {
        await Assert.That(FurionSemanticVersion.TryParse(null, out var fromNull)).IsFalse();
        await Assert.That(fromNull).IsNull();
        await Assert.That(FurionSemanticVersion.TryParse("   ", out var fromBlank)).IsFalse();
        await Assert.That(fromBlank).IsNull();
    }

    /// <summary>
    /// 验证非法文本抛格式异常、空白文本抛参数异常
    /// </summary>
    [Test]
    public async Task Parse_InvalidText_Throws()
    {
        await Assert.That(() => FurionSemanticVersion.Parse("not-a-version")).ThrowsExactly<FormatException>();
        await Assert.That(() => FurionSemanticVersion.Parse("  ")).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证文本输出可重新解析为同一版本
    /// </summary>
    [Test]
    public async Task ToString_RoundTripsThroughParse()
    {
        var version = FurionSemanticVersion.Parse("1.2.3-beta.1+build.5");

        await Assert.That(version.ToString()).IsEqualTo("1.2.3-beta.1+build.5");
        await Assert.That(FurionSemanticVersion.Parse(version.ToString())).IsEqualTo(version);
    }

    /// <summary>
    /// 验证与其它类型比较时相等判断返回假
    /// </summary>
    [Test]
    public async Task Equals_OtherType_ReturnsFalse()
        => await Assert.That(FurionSemanticVersion.Parse("1.0.0").Equals("1.0.0")).IsFalse();
}
