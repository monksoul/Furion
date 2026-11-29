// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 包完整性哈希表的测试
/// </summary>
/// <remarks>
/// 哈希表按插件标识单独保存，记录包内每个文件的 SHA256。
/// 校验比对磁盘文件与哈希表，文件缺失、被篡改或入口不在表里都返回 false。
/// 哈希表缺失或损坏时加载返回空，不抛异常。
/// </remarks>
public sealed class FurionPackageIntegrityTests
{
    /// <summary>
    /// 验证空包抛出参数空异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task WriteAsync_NullArchive_ThrowsArgumentNullException(CancellationToken cancellationToken)
    {
        using var testContext = new IntegrityContext();

        var exception = (await Assert.That(() => FurionPackageIntegrity.WriteAsync(null!, "demo", testContext.Options, testContext.Environment, cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("archive");
    }

    /// <summary>
    /// 验证保存全部文件哈希并跳过目录条目
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task WriteAsync_StoresHashesForAllFiles_SkipsDirectoryEntries(CancellationToken cancellationToken)
    {
        using var testContext = new IntegrityContext();
        using var archive = CreateArchive();

        await FurionPackageIntegrity.WriteAsync(archive, "demo", testContext.Options, testContext.Environment, cancellationToken);

        var table = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(testContext.TablePath))!;
        await Assert.That(table).Count().IsEqualTo(2);
        await Assert.That(table["furion-plugin.json"]).IsEqualTo(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("""{"id":"demo"}"""))));
        await Assert.That(table["assets/logo.txt"]).IsEqualTo(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("logo"))));
    }

    /// <summary>
    /// 验证加载回环一致
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Load_RoundTrip_ReturnsHashes(CancellationToken cancellationToken)
    {
        using var testContext = new IntegrityContext();
        using var archive = CreateArchive();
        await FurionPackageIntegrity.WriteAsync(archive, "demo", testContext.Options, testContext.Environment, cancellationToken);

        var table = FurionPackageIntegrity.Load(testContext.Options, testContext.Environment, "demo")!;

        await Assert.That(table).Count().IsEqualTo(2);
        await Assert.That(table["assets/logo.txt"]).IsEqualTo(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("logo"))));
    }

    /// <summary>
    /// 验证表文件缺失返回空
    /// </summary>
    [Test]
    public async Task Load_MissingFile_ReturnsNull()
    {
        using var testContext = new IntegrityContext();

        await Assert.That(FurionPackageIntegrity.Load(testContext.Options, testContext.Environment, "demo")).IsNull();
    }

    /// <summary>
    /// 验证表文件损坏返回空
    /// </summary>
    [Test]
    public async Task Load_CorruptJson_ReturnsNull()
    {
        using var testContext = new IntegrityContext();
        Directory.CreateDirectory(Path.GetDirectoryName(testContext.TablePath)!);
        File.WriteAllText(testContext.TablePath, "not-json");

        await Assert.That(FurionPackageIntegrity.Load(testContext.Options, testContext.Environment, "demo")).IsNull();
    }

    /// <summary>
    /// 验证安装目录新增可装载代码文件时校验失败
    /// </summary>
    [Test]
    public async Task Verify_ExtraLoadableFileOnDisk_ReturnsFalseWithThatFile()
    {
        using var testContext = new IntegrityContext();
        var installPath = testContext.CreateInstall("furion-plugin.json", "{}", "demo.dll", "dll", "injected.dll", "x");
        var table = TableOf(installPath, "furion-plugin.json", "demo.dll");

        var ok = FurionPackageIntegrity.Verify(installPath, "demo.dll", table, out var mismatch);

        await Assert.That(ok).IsFalse();
        await Assert.That(mismatch).IsEqualTo("injected.dll");
    }

    /// <summary>
    /// 验证安装目录新增依赖描述文件时校验失败
    /// </summary>
    /// <remarks>
    /// 依赖描述文件会改变装载器解析依赖的结果，属于装载面。
    /// </remarks>
    [Test]
    public async Task Verify_ExtraDepsJsonOnDisk_ReturnsFalseWithThatFile()
    {
        using var testContext = new IntegrityContext();
        var installPath = testContext.CreateInstall("furion-plugin.json", "{}", "demo.dll", "dll", "demo.deps.json", "{}");
        var table = TableOf(installPath, "furion-plugin.json", "demo.dll");

        var ok = FurionPackageIntegrity.Verify(installPath, "demo.dll", table, out var mismatch);

        await Assert.That(ok).IsFalse();
        await Assert.That(mismatch).IsEqualTo("demo.deps.json");
    }

    /// <summary>
    /// 验证安装目录新增运行时配置文件时校验失败
    /// </summary>
    [Test]
    public async Task Verify_ExtraRuntimeConfigOnDisk_ReturnsFalseWithThatFile()
    {
        using var testContext = new IntegrityContext();
        var installPath = testContext.CreateInstall("furion-plugin.json", "{}", "demo.dll", "dll", "demo.runtimeconfig.json", "{}");
        var table = TableOf(installPath, "furion-plugin.json", "demo.dll");

        var ok = FurionPackageIntegrity.Verify(installPath, "demo.dll", table, out var mismatch);

        await Assert.That(ok).IsFalse();
        await Assert.That(mismatch).IsEqualTo("demo.runtimeconfig.json");
    }

    /// <summary>
    /// 验证安装目录新增数据文件不影响校验
    /// </summary>
    [Test]
    public async Task Verify_ExtraDataFileOnDisk_StillPasses()
    {
        using var testContext = new IntegrityContext();
        var installPath = testContext.CreateInstall("furion-plugin.json", "{}", "demo.dll", "dll", "runtime-marker.txt", "x");
        var table = TableOf(installPath, "furion-plugin.json", "demo.dll");

        var ok = FurionPackageIntegrity.Verify(installPath, "demo.dll", table, out var mismatch);

        await Assert.That(ok).IsTrue();
        await Assert.That(mismatch).IsNull();
    }

    /// <summary>
    /// 验证清单与入口全部匹配返回真
    /// </summary>
    [Test]
    public async Task Verify_AllMatch_ReturnsTrueWithNullMismatch()
    {
        using var testContext = new IntegrityContext();
        var installPath = testContext.CreateInstall("furion-plugin.json", "{}", "demo.dll", "dll");
        var table = TableOf(installPath, "furion-plugin.json", "demo.dll");

        var ok = FurionPackageIntegrity.Verify(installPath, "demo.dll", table, out var mismatch);

        await Assert.That(ok).IsTrue();
        await Assert.That(mismatch).IsNull();
    }

    /// <summary>
    /// 验证空入口仅校验清单
    /// </summary>
    [Test]
    public async Task Verify_NullEntryFile_OnlyChecksManifest()
    {
        using var testContext = new IntegrityContext();
        var installPath = testContext.CreateInstall("furion-plugin.json", "{}");
        var table = TableOf(installPath, "furion-plugin.json");

        var ok = FurionPackageIntegrity.Verify(installPath, null, table, out var mismatch);

        await Assert.That(ok).IsTrue();
        await Assert.That(mismatch).IsNull();
    }

    /// <summary>
    /// 验证入口不在表中返回假并给出文件名
    /// </summary>
    [Test]
    public async Task Verify_EntryNotInTable_ReturnsFalseWithEntryFile()
    {
        using var testContext = new IntegrityContext();
        var installPath = testContext.CreateInstall("furion-plugin.json", "{}", "demo.dll", "dll");
        var table = TableOf(installPath, "furion-plugin.json");

        var ok = FurionPackageIntegrity.Verify(installPath, "demo.dll", table, out var mismatch);

        await Assert.That(ok).IsFalse();
        await Assert.That(mismatch).IsEqualTo("demo.dll");
    }

    /// <summary>
    /// 验证入口文件缺失返回假
    /// </summary>
    [Test]
    public async Task Verify_MissingFileOnDisk_ReturnsFalse()
    {
        using var testContext = new IntegrityContext();
        var installPath = testContext.CreateInstall("furion-plugin.json", "{}");
        var table = TableOf(installPath, "furion-plugin.json");
        table["demo.dll"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("dll")));

        var ok = FurionPackageIntegrity.Verify(installPath, "demo.dll", table, out var mismatch);

        await Assert.That(ok).IsFalse();
        await Assert.That(mismatch).IsEqualTo("demo.dll");
    }

    /// <summary>
    /// 验证文件被篡改返回假
    /// </summary>
    [Test]
    public async Task Verify_TamperedFile_ReturnsFalse()
    {
        using var testContext = new IntegrityContext();
        var installPath = testContext.CreateInstall("furion-plugin.json", "{}", "demo.dll", "dll");
        var table = TableOf(installPath, "furion-plugin.json", "demo.dll");
        File.WriteAllText(Path.Combine(installPath, "demo.dll"), "tampered");

        var ok = FurionPackageIntegrity.Verify(installPath, "demo.dll", table, out var mismatch);

        await Assert.That(ok).IsFalse();
        await Assert.That(mismatch).IsEqualTo("demo.dll");
    }

    /// <summary>
    /// 验证移除删除表文件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Remove_DeletesTableFile(CancellationToken cancellationToken)
    {
        using var testContext = new IntegrityContext();
        using var archive = CreateArchive();
        await FurionPackageIntegrity.WriteAsync(archive, "demo", testContext.Options, testContext.Environment, cancellationToken);
        await Assert.That(File.Exists(testContext.TablePath)).IsTrue();

        FurionPackageIntegrity.Remove(testContext.Options, testContext.Environment, "demo");

        await Assert.That(File.Exists(testContext.TablePath)).IsFalse();
    }

    /// <summary>
    /// 验证表文件缺失时移除不抛异常
    /// </summary>
    [Test]
    public async Task Remove_MissingFile_DoesNotThrow()
    {
        using var testContext = new IntegrityContext();

        FurionPackageIntegrity.Remove(testContext.Options, testContext.Environment, "demo");

        await Assert.That(File.Exists(testContext.TablePath)).IsFalse();
    }

    /// <summary>
    /// 验证哈希表键逃出安装目录时校验失败
    /// </summary>
    /// <remarks>
    /// 入口文件与表键都可能被篡改，逃出安装目录的键必须在读取前拒绝。
    /// </remarks>
    [Test]
    public async Task Verify_TableKeyEscapingInstallPath_IsRejected()
    {
        using var testContext = new IntegrityContext();
        var installPath = testContext.CreateInstall("furion-plugin.json", """{"id":"demo"}""");
        var outsidePath = Path.Combine(testContext.Environment.ContentRootPath, "escaped.dll");
        File.WriteAllText(outsidePath, "outside");
        var table = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [FurionDefaults.ManifestFileName] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(installPath, FurionDefaults.ManifestFileName)))),
            ["../escaped.dll"] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(outsidePath)))
        };

        var verified = FurionPackageIntegrity.Verify(installPath, "../escaped.dll", table, out var mismatch);

        await Assert.That(verified).IsFalse().Because("a table key escaping the install directory must never be hashed");
        await Assert.That(mismatch).IsEqualTo("../escaped.dll");
    }

    /// <summary>
    /// 验证加载时拒绝含逃逸键的哈希表
    /// </summary>
    /// <remarks>
    /// 数据目录里的表文件可被篡改，含逃出安装目录的键时整表视为不可用。
    /// </remarks>
    [Test]
    public async Task Load_TableKeyEscapingInstallPath_ReturnsNull()
    {
        using var testContext = new IntegrityContext();
        var tablePath = testContext.TablePath;
        Directory.CreateDirectory(Path.GetDirectoryName(tablePath)!);
        File.WriteAllText(tablePath, """{"furion-plugin.json":"AB","../escaped.dll":"CD"}""");

        var table = FurionPackageIntegrity.Load(testContext.Options, testContext.Environment, "demo");

        await Assert.That(table).IsNull().Because("a tampered table with an escaping key must be treated as unavailable");
    }

    /// <summary>
    /// 创建测试用包归档
    /// </summary>
    /// <returns>包归档</returns>
    private static ZipArchive CreateArchive()
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in new[] { ("furion-plugin.json", """{"id":"demo"}"""), ("assets/logo.txt", "logo") })
            {
                var entry = zip.CreateEntry(path);
                using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                writer.Write(content);
            }

            zip.CreateEntry("assets/");
        }

        stream.Position = 0;
        return new ZipArchive(stream, ZipArchiveMode.Read);
    }

    /// <summary>
    /// 按磁盘文件计算哈希表
    /// </summary>
    /// <param name="installPath">安装目录</param>
    /// <param name="files">相对文件名</param>
    /// <returns>哈希表</returns>
    private static Dictionary<string, string> TableOf(string installPath, params string[] files)
    {
        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            table[file] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(installPath, file))));
        }

        return table;
    }

    /// <summary>
    /// 包完整性测试的夹具
    /// </summary>
    /// <remarks>
    /// 创建可写临时目录与假宿主环境，结束时递归删除目录。
    /// 提供安装目录搭建与哈希表路径计算，验证篡改与校验行为。
    /// </remarks>
    private sealed class IntegrityContext : IDisposable
    {
        /// <summary>
        /// 初始化完整性测试上下文
        /// </summary>
        public IntegrityContext() => Environment = new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory());

        /// <summary>
        /// 宿主环境
        /// </summary>
        public TestHelpers.FakeEnvironment Environment { get; }

        /// <summary>
        /// 大脑配置
        /// </summary>
        public FurionOptions Options { get; } = new();

        /// <summary>
        /// 哈希表文件路径
        /// </summary>
        public string TablePath => FurionPackageIntegrity.GetFilePath(Options, Environment, "demo");

        /// <summary>
        /// 创建安装目录与文件
        /// </summary>
        /// <param name="pathContentPairs">相对路径与内容对</param>
        /// <returns>安装目录</returns>
        public string CreateInstall(params string[] pathContentPairs)
        {
            var installPath = Path.Combine(Environment.ContentRootPath, "install");
            Directory.CreateDirectory(installPath);
            for (var i = 0; i < pathContentPairs.Length; i += 2)
            {
                File.WriteAllText(Path.Combine(installPath, pathContentPairs[i]), pathContentPairs[i + 1]);
            }

            return installPath;
        }

        /// <inheritdoc />
        public void Dispose() => Directory.Delete(Environment.ContentRootPath, recursive: true);
    }
}
