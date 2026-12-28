// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件包读取与解包测试
/// </summary>
/// <remarks>
/// 从可寻址流、不可寻址流与归档都能读取清单。
/// 解包拒绝路径穿越条目并限制总量上限。
/// 包根多份清单与嵌套清单都拒绝。
/// </remarks>
public sealed class FurionPluginPackageReaderTests : IDisposable
{
    /// <summary>
    /// 测试用解包预算
    /// </summary>
    private const long TestExtractionBudget = 1024 * 1024;

    /// <summary>
    /// 临时目录
    /// </summary>
    private readonly string _tempDirectory = TestHelpers.CreateTempDirectory();

    /// <inheritdoc />
    public void Dispose() => TestHelpers.TryDeleteDirectory(_tempDirectory, wait: true);

    /// <summary>
    /// 验证解包拒绝符号链接条目
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExtractTo_SymbolicLinkEntry_IsRejected(CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("link");
            entry.ExternalAttributes = unchecked((int)0xA1FF0000);
            using var writer = new StreamWriter(entry.Open());
            writer.Write("../outside");
        }

        buffer.Position = 0;

        var exception = (await Assert.That(() => FurionPluginPackageReader.ExtractTo(buffer, _tempDirectory, TestExtractionBudget, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证解包超限时不留下半截文件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExtractTo_SizeLimitExceeded_LeavesNoPartialFile(CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("big.bin");
            using var writer = entry.Open();
            writer.Write(new byte[4096]);
        }

        buffer.Position = 0;
        var destination = Path.Combine(_tempDirectory, "oversize");

        var exception = (await Assert.That(() => FurionPluginPackageReader.ExtractTo(buffer, destination, 1024, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        await Assert.That(File.Exists(Path.Combine(destination, "big.bin"))).IsFalse();
    }

    /// <summary>
    /// 验证从包流读取清单
    /// </summary>
    [Test]
    public async Task ReadManifest_FromStream_ReturnsManifest()
    {
        using var package = TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo"));

        var manifest = FurionPluginPackageReader.ReadManifest(package);

        await Assert.That(manifest.Id).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证从不可寻址包流读取清单
    /// </summary>
    [Test]
    public async Task ReadManifest_NonSeekableStream_ReturnsManifest()
    {
        using var package = TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo"));
        using var stream = new TestHelpers.NonSeekableStream(package);

        var manifest = FurionPluginPackageReader.ReadManifest(stream);

        await Assert.That(manifest.Id).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证从归档读取清单
    /// </summary>
    [Test]
    public async Task ReadManifest_FromArchive_ReturnsManifest()
    {
        using var package = TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo"));
        var buffer = FurionPluginPackageReader.CopyToMemory(package, long.MaxValue);
        using var archive = FurionPluginPackageReader.OpenArchive(buffer);

        var manifest = FurionPluginPackageReader.ReadManifest(archive);

        await Assert.That(manifest.Id).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证缺少清单时抛出包异常
    /// </summary>
    [Test]
    public async Task ReadManifest_MissingManifest_ThrowsManifestNotFound()
    {
        using var package = TestHelpers.Package(("readme.txt", "x"));

        var exception = (await Assert.That(() => FurionPluginPackageReader.ReadManifest(package)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.manifest_not_found");
    }

    /// <summary>
    /// 验证归档缺少清单时抛出包异常
    /// </summary>
    [Test]
    public async Task ReadManifest_ArchiveMissingManifest_ThrowsManifestNotFound()
    {
        using var package = TestHelpers.Package(("readme.txt", "x"));
        var buffer = FurionPluginPackageReader.CopyToMemory(package, long.MaxValue);
        using var archive = FurionPluginPackageReader.OpenArchive(buffer);

        var exception = (await Assert.That(() => FurionPluginPackageReader.ReadManifest(archive)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.manifest_not_found");
    }

    /// <summary>
    /// 验证非法 zip 抛出包非法异常
    /// </summary>
    [Test]
    public async Task ReadManifest_InvalidZip_ThrowsInvalidPackage()
    {
        using var package = new MemoryStream("not a zip"u8.ToArray());

        var exception = (await Assert.That(() => FurionPluginPackageReader.ReadManifest(package)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证空包流抛出参数空异常
    /// </summary>
    [Test]
    public async Task ReadManifest_NullStream_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => FurionPluginPackageReader.ReadManifest((Stream)null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("package");
    }

    /// <summary>
    /// 验证从流解包到目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExtractTo_FromStream_ExtractsAllEntries(CancellationToken cancellationToken)
    {
        using var package = TestHelpers.Package(("a.txt", "1"), ("sub/b.txt", "2"), ("empty/", ""));

        FurionPluginPackageReader.ExtractTo(package, _tempDirectory, TestExtractionBudget, cancellationToken);

        await Assert.That(File.ReadAllText(Path.Combine(_tempDirectory, "a.txt"))).IsEqualTo("1");
        await Assert.That(File.ReadAllText(Path.Combine(_tempDirectory, "sub", "b.txt"))).IsEqualTo("2");
        await Assert.That(Directory.Exists(Path.Combine(_tempDirectory, "empty"))).IsTrue();
    }

    /// <summary>
    /// 验证从归档解包到目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExtractTo_FromArchive_ExtractsAllEntries(CancellationToken cancellationToken)
    {
        using var package = TestHelpers.Package(("a.txt", "1"));
        var buffer = FurionPluginPackageReader.CopyToMemory(package, long.MaxValue);
        using var archive = FurionPluginPackageReader.OpenArchive(buffer);

        FurionPluginPackageReader.ExtractTo(archive, _tempDirectory, TestExtractionBudget, cancellationToken);

        await Assert.That(File.ReadAllText(Path.Combine(_tempDirectory, "a.txt"))).IsEqualTo("1");
    }

    /// <summary>
    /// 验证从不可寻址流解包到目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExtractTo_NonSeekableStream_ExtractsAllEntries(CancellationToken cancellationToken)
    {
        using var package = TestHelpers.Package(("a.txt", "1"), ("sub/b.txt", "2"));
        using var stream = new TestHelpers.NonSeekableStream(package);

        FurionPluginPackageReader.ExtractTo(stream, _tempDirectory, TestExtractionBudget, cancellationToken);

        await Assert.That(File.ReadAllText(Path.Combine(_tempDirectory, "a.txt"))).IsEqualTo("1");
        await Assert.That(File.ReadAllText(Path.Combine(_tempDirectory, "sub", "b.txt"))).IsEqualTo("2");
    }

    /// <summary>
    /// 验证包内固定时间不写入解包文件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExtractTo_FixedArchiveTimestamp_UsesExtractionTime(CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("a.txt");
            entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write("1");
        }

        buffer.Position = 0;
        var before = DateTime.UtcNow.AddSeconds(-2);
        FurionPluginPackageReader.ExtractTo(buffer, _tempDirectory, TestExtractionBudget, cancellationToken);
        var after = DateTime.UtcNow.AddSeconds(2);

        var stamp = File.GetLastWriteTimeUtc(Path.Combine(_tempDirectory, "a.txt"));
        await Assert.That(stamp >= before).IsTrue();
        await Assert.That(stamp <= after).IsTrue();
    }

    /// <summary>
    /// 验证穿越条目被拒绝
    /// </summary>
    /// <param name="entryPath">入口路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("../evil.txt")]
    [Arguments("a/../../evil.txt")]
    [Arguments("/evil.txt")]
    public async Task ExtractTo_TraversalEntry_ThrowsInvalidPackage(string entryPath, CancellationToken cancellationToken)
    {
        using var package = TestHelpers.Package((entryPath, "x"));

        var exception = (await Assert.That(() => FurionPluginPackageReader.ExtractTo(package, _tempDirectory, TestExtractionBudget, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证目标目录带尾分隔符时照常解包
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExtractTo_TrailingSeparatorDirectory_Extracts(CancellationToken cancellationToken)
    {
        using var package = TestHelpers.Package(("a.txt", "1"));

        FurionPluginPackageReader.ExtractTo(package, _tempDirectory + Path.DirectorySeparatorChar, TestExtractionBudget, cancellationToken);

        await Assert.That(File.ReadAllText(Path.Combine(_tempDirectory, "a.txt"))).IsEqualTo("1");
    }

    /// <summary>
    /// 验证空白目标目录抛出参数异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExtractTo_BlankDirectory_ThrowsArgumentException(CancellationToken cancellationToken)
    {
        var exception = (await Assert.That(() => FurionPluginPackageReader.ExtractTo(new MemoryStream(), " ", TestExtractionBudget, cancellationToken)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("destinationDirectory");
    }

    /// <summary>
    /// 验证空归档抛出参数空异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExtractTo_NullArchive_ThrowsArgumentNullException(CancellationToken cancellationToken)
    {
        var exception = (await Assert.That(() => FurionPluginPackageReader.ExtractTo((ZipArchive)null!, _tempDirectory, TestExtractionBudget, cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("archive");
    }

    /// <summary>
    /// 验证解包总量超限被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExtractTo_ExceedsBudget_ThrowsInvalidPackage(CancellationToken cancellationToken)
    {
        using var package = TestHelpers.Package(("a.txt", "12345"), ("b.txt", "67890"));

        var exception = (await Assert.That(() => FurionPluginPackageReader.ExtractTo(package, _tempDirectory, 9, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证负预算被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExtractTo_NegativeBudget_ThrowsArgumentOutOfRangeException(CancellationToken cancellationToken)
    {
        var exception = (await Assert.That(() => FurionPluginPackageReader.ExtractTo(new MemoryStream(), _tempDirectory, -1, cancellationToken)).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("maxExtractedBytes");
        using var package = TestHelpers.Package(("a.txt", "1"));
        var buffer = FurionPluginPackageReader.CopyToMemory(package, long.MaxValue);
        using var archive = FurionPluginPackageReader.OpenArchive(buffer);
        var exception2 = (await Assert.That(() => FurionPluginPackageReader.ExtractTo(archive, _tempDirectory, -1, cancellationToken)).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("maxExtractedBytes");
    }

    /// <summary>
    /// 验证超大清单条目被拒绝
    /// </summary>
    [Test]
    public async Task ReadManifest_OversizedEntry_ThrowsInvalidPackage()
    {
        using var package = TestHelpers.Package((FurionDefaults.ManifestFileName, new string('a', 1024 * 1024 + 1)));

        var exception = (await Assert.That(() => FurionPluginPackageReader.ReadManifest(package)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证复制可寻址流会先复位
    /// </summary>
    [Test]
    public async Task CopyToMemory_SeekableStream_ResetsPositionFirst()
    {
        using var stream = new MemoryStream("abcdef"u8.ToArray());
        stream.Position = stream.Length;

        var buffer = FurionPluginPackageReader.CopyToMemory(stream, long.MaxValue);

        await Assert.That(Encoding.UTF8.GetString(buffer.ToArray())).IsEqualTo("abcdef");
    }

    /// <summary>
    /// 验证复制不可寻址流从当前位置开始
    /// </summary>
    [Test]
    public async Task CopyToMemory_NonSeekableStream_CopiesRemainder()
    {
        using var inner = new MemoryStream("abcdef"u8.ToArray());
        inner.Position = 3;
        using var stream = new TestHelpers.NonSeekableStream(inner);

        var buffer = FurionPluginPackageReader.CopyToMemory(stream, long.MaxValue);

        await Assert.That(Encoding.UTF8.GetString(buffer.ToArray())).IsEqualTo("def");
    }

    /// <summary>
    /// 验证复制超过字节上限被拒绝
    /// </summary>
    [Test]
    public async Task CopyToMemory_ExceedsLimit_ThrowsInvalidPackage()
    {
        using var stream = new MemoryStream(new byte[64]);

        var exception = (await Assert.That(() => FurionPluginPackageReader.CopyToMemory(stream, 16)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        await Assert.That(exception.Message).Contains("exceeds the limit 16 bytes");
    }

    /// <summary>
    /// 验证打开非法归档抛出包异常且缓冲仍由调用方持有
    /// </summary>
    [Test]
    public async Task OpenArchive_InvalidZip_ThrowsAndKeepsBufferOwnedByCaller()
    {
        using var buffer = new MemoryStream("not a zip"u8.ToArray());

        var exception = (await Assert.That(() => FurionPluginPackageReader.OpenArchive(buffer)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        await Assert.That(buffer.CanRead).IsTrue();
    }

    /// <summary>
    /// 验证打开空缓冲抛出参数空异常
    /// </summary>
    [Test]
    public async Task OpenArchive_NullBuffer_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => FurionPluginPackageReader.OpenArchive(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("buffer");
    }

    /// <summary>
    /// 验证静态内容文件声明命中包内文件时不抛异常
    /// </summary>
    [Test]
    public void ValidateContentFiles_Hit_Passes()
    {
        using var package = TestHelpers.Package(("assets/logo.txt", "x"));
        var buffer = FurionPluginPackageReader.CopyToMemory(package, long.MaxValue);
        using var archive = FurionPluginPackageReader.OpenArchive(buffer);
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/logo", File = "assets/logo.txt" }] };

        FurionPluginPackageReader.ValidateContentFiles(archive, manifest);
    }

    /// <summary>
    /// 验证内容文件缺失、大小写不符或以目录条目出现时判包无效
    /// </summary>
    /// <param name="entryName">包内条目名</param>
    /// <param name="entryContent">包内条目内容</param>
    /// <param name="manifestFile">清单声明的文件</param>
    [Test]
    [Arguments("other.txt", "x", "assets/logo.txt")]
    [Arguments("assets/Logo.txt", "x", "assets/logo.txt")]
    [Arguments("assets/", "", "assets")]
    public async Task ValidateContentFiles_InvalidContentEntry_ThrowsInvalidPackage(string entryName, string entryContent, string manifestFile)
    {
        using var package = TestHelpers.Package((entryName, entryContent));
        var buffer = FurionPluginPackageReader.CopyToMemory(package, long.MaxValue);
        using var archive = FurionPluginPackageReader.OpenArchive(buffer);
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/logo", File = manifestFile }] };

        var exception = (await Assert.That(() => FurionPluginPackageReader.ValidateContentFiles(archive, manifest)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证图标命中包内文件时不抛异常
    /// </summary>
    [Test]
    public void ValidateContentFiles_IconPresent_Passes()
    {
        using var package = TestHelpers.Package(("assets/icon.svg", "<svg/>"));
        var buffer = FurionPluginPackageReader.CopyToMemory(package, long.MaxValue);
        using var archive = FurionPluginPackageReader.OpenArchive(buffer);
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Icon = "assets/icon.svg",
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };

        FurionPluginPackageReader.ValidateContentFiles(archive, manifest);
    }

    /// <summary>
    /// 验证图标未随包携带时判包无效
    /// </summary>
    [Test]
    public async Task ValidateContentFiles_MissingIcon_ThrowsInvalidPackage()
    {
        using var package = TestHelpers.Package(("wwwroot/index.html", "<html/>"));
        var buffer = FurionPluginPackageReader.CopyToMemory(package, long.MaxValue);
        using var archive = FurionPluginPackageReader.OpenArchive(buffer);
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Icon = "assets/icon.svg",
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };

        var exception = (await Assert.That(() => FurionPluginPackageReader.ValidateContentFiles(archive, manifest)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证空归档与空清单抛出参数空异常
    /// </summary>
    [Test]
    public async Task ValidateContentFiles_NullArguments_ThrowsArgumentNullException()
    {
        using var package = TestHelpers.Package(("a.txt", "x"));
        var buffer = FurionPluginPackageReader.CopyToMemory(package, long.MaxValue);
        using var archive = FurionPluginPackageReader.OpenArchive(buffer);
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0" };

        var exception = (await Assert.That(() => FurionPluginPackageReader.ValidateContentFiles(null!, manifest)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("archive");
        var exception2 = (await Assert.That(() => FurionPluginPackageReader.ValidateContentFiles(archive, null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("manifest");
    }

    /// <summary>
    /// 验证清单重复或不在根目录时判包无效
    /// </summary>
    /// <param name="secondEntry">第二个清单条目路径</param>
    /// <param name="expected">期望的错误信息片段</param>
    [Test]
    [Arguments("furion-plugin.json", "exactly one")]
    [Arguments("lib/net11.0/furion-plugin.json", "package root")]
    public async Task ReadManifest_AmbiguousManifest_ThrowsInvalidPackage(string secondEntry, string expected)
    {
        var json = """{ "id": "demo", "name": "demo", "version": "1.0.0" }""";
        using var package = TestHelpers.Package(("furion-plugin.json", json), (secondEntry, json));
        var buffer = FurionPluginPackageReader.CopyToMemory(package, long.MaxValue);
        using var archive = FurionPluginPackageReader.OpenArchive(buffer);

        var exception = (await Assert.That(() => FurionPluginPackageReader.ReadManifest(archive)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        await Assert.That(exception.Message).Contains(expected);
    }

    /// <summary>
    /// 验证只有嵌套清单时判包无效
    /// </summary>
    [Test]
    public async Task ReadManifest_NestedManifestOnly_ThrowsInvalidPackage()
    {
        var json = """{ "id": "demo", "name": "demo", "version": "1.0.0" }""";
        using var package = TestHelpers.Package(("sub/furion-plugin.json", json));
        var buffer = FurionPluginPackageReader.CopyToMemory(package, long.MaxValue);
        using var archive = FurionPluginPackageReader.OpenArchive(buffer);

        var exception = (await Assert.That(() => FurionPluginPackageReader.ReadManifest(archive)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证包根清单名大小写不敏感
    /// </summary>
    [Test]
    public async Task ReadManifest_UppercaseRootManifest_Accepted()
    {
        using var package = TestHelpers.Package(("FURION-PLUGIN.JSON", """{ "id": "demo", "name": "demo", "version": "1.0.0", "entry": "demo.dll" }"""));
        var buffer = FurionPluginPackageReader.CopyToMemory(package, long.MaxValue);
        using var archive = FurionPluginPackageReader.OpenArchive(buffer);

        var manifest = FurionPluginPackageReader.ReadManifest(archive);

        await Assert.That(manifest.Id).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证多目标层内的入口程序集与清单共存
    /// </summary>
    [Test]
    public async Task ReadManifest_LayeredPackage_ReadsRootManifest()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "Demo.dll", TargetFrameworks = ["net11.0", "netstandard2.0"] };
        using var package = TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(manifest)), ("lib/net11.0/Demo.dll", "x"), ("lib/netstandard2.0/Demo.dll", "x"));
        var buffer = FurionPluginPackageReader.CopyToMemory(package, long.MaxValue);
        using var archive = FurionPluginPackageReader.OpenArchive(buffer);

        var parsed = FurionPluginPackageReader.ReadManifest(archive);

        await Assert.That(parsed.TargetFrameworks).IsEquivalentTo(["net11.0", "netstandard2.0"], CollectionOrdering.Matching);
        await Assert.That(parsed.Entry).IsEqualTo("Demo.dll");
    }
}
