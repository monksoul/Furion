// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 包内入口路径裁决的分层布局测试
/// </summary>
/// <remarks>
/// 覆盖 lib 分层命中、大小写不一致、目标框架过滤与非 lib 嵌套目录排除。
/// 裁决只读路径名，用例只提供路径集合，不落真实文件。
/// </remarks>
public sealed class FurionPackageEntryPathsLayerTests
{
    /// <summary>
    /// 目标框架过滤命中声明的分层目录
    /// </summary>
    [Test]
    public async Task Resolve_DeclaredFramework_MatchesLayer()
    {
        var result = FurionPackageEntryPaths.Resolve(
            ["lib/net11.0/Acme.dll", "lib/net8.0/Acme.dll"],
            "Acme.dll",
            ["net11.0"]);

        await Assert.That(result).IsEquivalentTo(["lib/net11.0/Acme.dll"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 声明多个目标框架时命中全部对应分层
    /// </summary>
    [Test]
    public async Task Resolve_MultipleDeclaredFrameworks_MatchesEveryLayer()
    {
        var result = FurionPackageEntryPaths.Resolve(
            ["lib/net11.0/Acme.dll", "lib/netstandard2.1/Acme.dll", "lib/net8.0/Acme.dll"],
            "Acme.dll",
            ["net11.0", "netstandard2.1"]);

        await Assert.That(result).IsEquivalentTo(["lib/net11.0/Acme.dll", "lib/netstandard2.1/Acme.dll"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 未声明目标框架时接受任意分层目录
    /// </summary>
    [Test]
    public async Task Resolve_NoDeclaredFramework_AcceptsAnyLayer()
    {
        var result = FurionPackageEntryPaths.Resolve(
            ["lib/net11.0/Acme.dll", "lib/net8.0/Acme.dll"],
            "Acme.dll",
            null);

        await Assert.That(result).IsEquivalentTo(["lib/net11.0/Acme.dll", "lib/net8.0/Acme.dll"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 分层目录里的文件名大小写与声明不一致时按包内实际写法返回
    /// </summary>
    [Test]
    public async Task Resolve_LayerLeafCaseDiffers_ReturnsPackageSpelling()
    {
        var result = FurionPackageEntryPaths.Resolve(
            ["lib/net11.0/acme.dll"],
            "Acme.dll",
            ["net11.0"]);

        await Assert.That(result).IsEquivalentTo(["lib/net11.0/acme.dll"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 同一声明同时命中扁平条目与分层条目时两条都返回
    /// </summary>
    [Test]
    public async Task Resolve_FlatAndLayerBothPresent_ReturnsBothSorted()
    {
        var result = FurionPackageEntryPaths.Resolve(
            ["lib/net11.0/Acme.dll", "Acme.dll"],
            "Acme.dll",
            ["net11.0"]);

        await Assert.That(result).IsEquivalentTo(["Acme.dll", "lib/net11.0/Acme.dll"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 非 lib 根目录下的同名文件不作为分层入口
    /// </summary>
    [Test]
    public async Task Resolve_NonLibDirectory_Ignored()
    {
        var result = FurionPackageEntryPaths.Resolve(
            ["runtimes/win-x64/Acme.dll", "ref/Acme.dll", "Acme.dll"],
            "Acme.dll",
            null);

        await Assert.That(result).IsEquivalentTo(["Acme.dll"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// lib 根下的同名文件不作为分层入口
    /// </summary>
    [Test]
    public async Task Resolve_FileDirectlyUnderLibRoot_Ignored()
    {
        var result = FurionPackageEntryPaths.Resolve(["lib/Acme.dll"], "Acme.dll", null);

        await Assert.That(result).IsEmpty();
    }

    /// <summary>
    /// 反斜杠分隔的包内路径被归一为正斜杠后参与裁决
    /// </summary>
    [Test]
    public async Task Resolve_BackslashSeparatedEntries_Normalized()
    {
        var result = FurionPackageEntryPaths.Resolve(
            [@"lib\net11.0\Acme.dll"],
            "Acme.dll",
            ["net11.0"]);

        await Assert.That(result).IsEquivalentTo(["lib/net11.0/Acme.dll"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 条目集合里的空值与空白项被忽略
    /// </summary>
    [Test]
    public async Task Resolve_BlankEntries_Ignored()
    {
        var result = FurionPackageEntryPaths.Resolve([null!, "", "   ", "Acme.dll"], "Acme.dll", null);

        await Assert.That(result).IsEquivalentTo(["Acme.dll"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 空白目标框架被忽略，不参与分层过滤
    /// </summary>
    [Test]
    public async Task Resolve_BlankDeclaredFramework_Ignored()
    {
        var result = FurionPackageEntryPaths.Resolve(
            ["lib/net11.0/Acme.dll", "lib/net8.0/Acme.dll"],
            "Acme.dll",
            ["", "  "]);

        await Assert.That(result).IsEquivalentTo(["lib/net11.0/Acme.dll", "lib/net8.0/Acme.dll"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 反斜杠形态的 entry 声明与正斜杠条目同样命中
    /// </summary>
    [Test]
    public async Task Resolve_BackslashDeclaredEntry_MatchesForwardSlashEntry()
    {
        var result = FurionPackageEntryPaths.Resolve(
            ["lib/net11.0/Acme.dll"],
            @"lib\net11.0\Acme.dll",
            ["net11.0"]);

        await Assert.That(result).IsEquivalentTo(["lib/net11.0/Acme.dll"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 条目集合为空引用时拒绝
    /// </summary>
    [Test]
    public async Task Resolve_NullEntries_Throws()
        => await Assert.That(() => FurionPackageEntryPaths.Resolve(null!, "Acme.dll", null)).ThrowsExactly<ArgumentNullException>();
}
