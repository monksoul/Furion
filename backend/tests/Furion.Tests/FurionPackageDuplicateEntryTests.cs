// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.IO.Compression;
using System.Text;

namespace Furion.Tests;

/// <summary>
/// 插件包解包重复条目测试
/// </summary>
/// <remarks>
/// 归档条目名按平台分隔符规范化后不得指向同一目标文件。
/// 重复条目会让后写入的条目静默覆盖先写入的条目，必须在写文件前拒绝。
/// </remarks>
public sealed class FurionPackageDuplicateEntryTests
{
    /// <summary>
    /// 验证路径归一后重复的条目被拒
    /// </summary>
    /// <param name="first">首个条目名</param>
    /// <param name="second">第二个条目名</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("dup/a.txt", "dup\\a.txt")]
    [Arguments("dup/a.txt", "dup/a.txt")]
    public async Task ExtractTo_DuplicateEntry_RejectsInvalidPackage(string first, string second, CancellationToken cancellationToken)
    {
        using var package = CreateArchive([(first, "first"), (second, "second")]);
        var destination = TestHelpers.CreateTempDirectory();
        try
        {
            var exception = (await Assert.That(() => FurionPluginPackageReader.ExtractTo(package, destination, 1024 * 1024, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;
            await Assert.That(exception.Message).Contains("duplicated after path normalization");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(destination);
        }
    }

    /// <summary>
    /// 构建含指定条目的 zip 归档
    /// </summary>
    /// <param name="entries">条目名与文本内容</param>
    /// <returns>归档</returns>
    private static ZipArchive CreateArchive((string Name, string Content)[] entries)
    {
        var stream = new MemoryStream();
        using (var writer = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = writer.CreateEntry(name);
                using var target = entry.Open();
                var bytes = Encoding.UTF8.GetBytes(content);
                target.Write(bytes, 0, bytes.Length);
            }
        }

        stream.Position = 0;
        return new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
    }
}
