// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 插件包入口程序集物理路径裁决的测试
/// </summary>
/// <remarks>
/// 打包写侧与安装读侧共用同一个裁决器，两边的命中口径必须一致。
/// 覆盖平铺、分层、大小写不一致与未命中四类情形。
/// </remarks>
public sealed class FurionPackageEntryPathsTests
{
    /// <summary>
    /// 验证扁平入口按物理路径解析
    /// </summary>
    /// <param name="entries">包内条目</param>
    /// <param name="expected">期望的解析结果</param>
    [Test]
    [Arguments(new[] { "Demo.dll", "furion-plugin.json" }, new[] { "Demo.dll" })]
    [Arguments(new[] { "DEMO.DLL", "furion-plugin.json" }, new[] { "DEMO.DLL" })]
    public async Task Resolve_FlatEntry_ReturnsPhysicalPath(string[] entries, string[] expected)
    {
        var resolved = FurionPackageEntryPaths.Resolve(entries, "Demo.dll", null);

        await Assert.That(resolved).IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证分层布局按声明的目标框架命中
    /// </summary>
    [Test]
    public async Task Resolve_LayeredEntry_ReturnsLayerPath()
    {
        var resolved = FurionPackageEntryPaths.Resolve(["lib/net11.0/Demo.dll", "lib/net9.0/Demo.dll"], "Demo.dll", ["net11.0"]);

        await Assert.That(resolved).IsEquivalentTo(["lib/net11.0/Demo.dll"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证带子目录的入口按完整相对路径命中，不按文件名误命中其他目录
    /// </summary>
    [Test]
    public async Task Resolve_NestedEntry_MatchesWholeRelativePathOnly()
    {
        var resolved = FurionPackageEntryPaths.Resolve(
            ["lib/net11.0/sub/Demo.dll", "lib/net11.0/other/Demo.dll", "lib/net11.0/Demo.dll"],
            "sub/Demo.dll",
            ["net11.0"]);

        await Assert.That(resolved).IsEquivalentTo(["lib/net11.0/sub/Demo.dll"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证分层目录里的子目录不会顶替目标框架
    /// </summary>
    [Test]
    public async Task Resolve_FrameworkWithSubdirectory_IsNotTreatedAsFramework()
    {
        var resolved = FurionPackageEntryPaths.Resolve(["lib/net11.0/sub/Demo.dll"], "Demo.dll", ["net11.0"]);

        await Assert.That(resolved).IsEmpty();
    }

    /// <summary>
    /// 验证未声明入口时返回空集合
    /// </summary>
    [Test]
    public async Task Resolve_NoEntry_ReturnsEmpty()
    {
        await Assert.That(FurionPackageEntryPaths.Resolve(["Demo.dll"], null, null)).IsEmpty();
        await Assert.That(FurionPackageEntryPaths.Resolve(["Demo.dll"], "   ", null)).IsEmpty();
    }

    /// <summary>
    /// 验证包内没有声明的入口时返回空集合
    /// </summary>
    [Test]
    public async Task Resolve_EntryAbsent_ReturnsEmpty()
    {
        await Assert.That(FurionPackageEntryPaths.Resolve(["Other.dll"], "Demo.dll", null)).IsEmpty();
    }
}
