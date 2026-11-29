// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 插件包条目数上限的测试
/// </summary>
/// <remarks>
/// 经典目录声明条目数为 0xFFFF 时必须有 zip64 记录，否则按包非法拒绝。
/// 合法包照常打开并读出条目。
/// </remarks>
public sealed class FurionPluginPackageReaderEntryLimitTests
{
    /// <summary>
    /// 验证经典目录声明条目数达到上限值且没有 zip64 记录时拒绝
    /// </summary>
    [Test]
    public async Task EnsureEntryCountWithinLimit_ClassicSentinelWithoutZip64_IsRejected()
    {
        using var package = PatchClassicEntryCountToSentinel(TestHelpers.Package(("a.txt", "1")));

        var exception = (await Assert.That(() => FurionPluginPackageReader.EnsureEntryCountWithinLimit(package)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        await Assert.That(exception.Message).Contains("zip64");
    }

    /// <summary>
    /// 验证打开内存归档时同样拒绝没有 zip64 记录的上限值声明
    /// </summary>
    [Test]
    public async Task OpenArchive_ClassicSentinelWithoutZip64_IsRejected()
    {
        using var package = PatchClassicEntryCountToSentinel(TestHelpers.Package(("a.txt", "1")));

        var exception = (await Assert.That(() => FurionPluginPackageReader.OpenArchive(package)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        await Assert.That(exception.Message).Contains("zip64");
    }

    /// <summary>
    /// 验证直接打开可寻址流归档时同样拒绝没有 zip64 记录的上限值声明
    /// </summary>
    [Test]
    public async Task OpenArchiveDirect_ClassicSentinelWithoutZip64_IsRejected()
    {
        using var package = PatchClassicEntryCountToSentinel(TestHelpers.Package(("a.txt", "1")));

        var exception = (await Assert.That(() => FurionPluginPackageReader.OpenArchiveDirect(package)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        await Assert.That(exception.Message).Contains("zip64");
    }

    /// <summary>
    /// 验证合法包照常打开并读出全部条目
    /// </summary>
    [Test]
    public async Task OpenArchive_NormalPackage_ReturnsEntries()
    {
        using var package = TestHelpers.Package(
            ("furion-plugin.json", """{ "id": "demo", "name": "demo", "version": "1.0.0" }"""),
            ("demo.dll", "stub"));

        using var archive = FurionPluginPackageReader.OpenArchive(package);

        await Assert.That(archive.Entries).Count().IsEqualTo(2);
    }

    /// <summary>
    /// 把经典目录的条目数写成上限值并清掉 zip64 记录定位
    /// </summary>
    /// <param name="source">原始包流</param>
    /// <returns>改写后的包流</returns>
    private static MemoryStream PatchClassicEntryCountToSentinel(MemoryStream source)
    {
        var bytes = source.ToArray();
        var eocd = FindEndOfCentralDirectory(bytes);
        bytes[eocd + 8] = 0xFF;
        bytes[eocd + 9] = 0xFF;
        bytes[eocd + 10] = 0xFF;
        bytes[eocd + 11] = 0xFF;
        return new MemoryStream(bytes);
    }

    /// <summary>
    /// 定位中央目录结束标记
    /// </summary>
    /// <param name="bytes">归档字节</param>
    /// <returns>结束标记起始偏移</returns>
    /// <exception cref="InvalidOperationException">归档没有中央目录结束标记时抛出</exception>
    private static int FindEndOfCentralDirectory(byte[] bytes)
    {
        for (var index = bytes.Length - 22; index >= 0; index--)
        {
            if (bytes[index] == 0x50 && bytes[index + 1] == 0x4B && bytes[index + 2] == 0x05 && bytes[index + 3] == 0x06)
            {
                return index;
            }
        }

        throw new InvalidOperationException("The test package has no end of central directory record.");
    }
}
