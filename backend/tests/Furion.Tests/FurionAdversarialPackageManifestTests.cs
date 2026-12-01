// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Web.Endpoints;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 包与清单对抗边界测试
/// </summary>
/// <remarks>
/// 覆盖 zip 长度谎言炸弹、备用数据流条目、穿越变体、符号链接属性与清单注入。
/// 解包以真实字节计数封顶，不安全条目按包异常拒绝。
/// </remarks>
public sealed class FurionAdversarialPackageManifestTests : IDisposable
{
    /// <summary>
    /// 签名协议替身
    /// </summary>
    private static readonly FurionPackageSignatureProtocol s_signature = new();

    /// <summary>
    /// 测试用解包预算
    /// </summary>
    private const long TestExtractionBudget = 1024 * 1024;

    /// <summary>
    /// 临时目录
    /// </summary>
    private readonly string _tempDirectory = TestHelpers.CreateTempDirectory();

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_tempDirectory, recursive: true);

    /// <summary>
    /// 验证存储型条目谎报未压缩大小时按真实字节封顶
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExtractTo_StoredEntryLyingUncompressedSize_EnforcesRealByteBudget(CancellationToken cancellationToken)
    {
        using var package = LyingSizePackage("bomb.bin", 4 * 1024 * 1024, 16);
        var destination = Path.Combine(_tempDirectory, "root");

        var exception = (await Assert.That(() => FurionPluginPackageReader.ExtractTo(package, destination, 64 * 1024, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        var extracted = Path.Combine(destination, "bomb.bin");
        await Assert.That(!File.Exists(extracted) || new FileInfo(extracted).Length <= 64 * 1024).IsTrue().Because("the extracted entry must not exceed the byte budget");
    }

    /// <summary>
    /// 验证可寻址包流的存储型条目同样按真实字节封顶
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExtractTo_FromArchiveStoredEntryLyingSize_EnforcesRealByteBudget(CancellationToken cancellationToken)
    {
        using var package = LyingSizePackage("bomb.bin", 4 * 1024 * 1024, 16);
        using var archive = FurionPluginPackageReader.OpenArchive(package);
        var destination = Path.Combine(_tempDirectory, "archive-root");

        var exception = (await Assert.That(() => FurionPluginPackageReader.ExtractTo(archive, destination, 64 * 1024, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证无压缩条目按声明大小如实封顶
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExtractTo_StoredEntryHonestSize_AppliesDeclaredBudget(CancellationToken cancellationToken)
    {
        using var package = TestHelpers.Package(("raw.bin", new string('x', 4096)));

        var exception = (await Assert.That(() => FurionPluginPackageReader.ExtractTo(package, Path.Combine(_tempDirectory, "honest"), 1024, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证备用数据流条目名一律拒绝
    /// </summary>
    /// <param name="entryName">条目名</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("payload:stream")]
    [Arguments("sub/payload:stream")]
    [Arguments("payload::$DATA")]
    public async Task ExtractTo_AlternateDataStreamEntry_RejectsInvalidPackage(string entryName, CancellationToken cancellationToken)
    {
        using var package = TestHelpers.Package((entryName, "x"));

        var exception = (await Assert.That(() => FurionPluginPackageReader.ExtractTo(package, Path.Combine(_tempDirectory, "ads"), TestExtractionBudget, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证穿越变体一律不越出目标目录
    /// </summary>
    /// <param name="entryName">条目名</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("../evil.txt")]
    [Arguments("..\\evil.txt")]
    [Arguments("a/../../evil.txt")]
    [Arguments("a\\..\\..\\evil.txt")]
    [Arguments("/evil.txt")]
    [Arguments("\\evil.txt")]
    [Arguments("C:/evil.txt")]
    [Arguments("C:\\evil.txt")]
    [Arguments("//server/share/evil.txt")]
    [Arguments("\\\\server\\share\\evil.txt")]
    [Arguments("sub/./../../evil.txt")]
    [Arguments("....//evil.txt")]
    [Arguments("..\u202E/evil.txt")]
    public async Task ExtractTo_TraversalVariants_NeverEscapeDestination(string entryName, CancellationToken cancellationToken)
    {
        using var package = TestHelpers.Package((entryName, "x"));
        var destination = Path.Combine(_tempDirectory, "traversal");

        try
        {
            FurionPluginPackageReader.ExtractTo(package, destination, TestExtractionBudget, cancellationToken);
        }
        catch (FurionPluginPackageException exception)
        {
            await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        }

        await Assert.That(File.Exists(Path.Combine(_tempDirectory, "evil.txt"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(Path.GetDirectoryName(_tempDirectory)!, "evil.txt"))).IsFalse();
    }

    /// <summary>
    /// 验证不安全条目名一律按包非法拒绝
    /// </summary>
    /// <param name="entryName">条目名</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("trailing./x.txt")]
    [Arguments("trailing /x.txt")]
    [Arguments("dots.../x.txt")]
    [Arguments("control\u0000name.txt")]
    [Arguments("control\u001Fname.txt")]
    [Arguments("./a.txt")]
    [Arguments("a/./b.txt")]
    [Arguments("NUL")]
    [Arguments("NUL.json")]
    [Arguments("CON.txt")]
    [Arguments("COM1")]
    [Arguments("LPT1.log")]
    [Arguments("AUX")]
    [Arguments("PRN.data")]
    [Arguments("sub/COM2.dll")]
    public async Task ExtractTo_UnsafeEntryName_RejectsInvalidPackage(string entryName, CancellationToken cancellationToken)
    {
        using var package = TestHelpers.Package((entryName, "x"));

        var exception = (await Assert.That(() => FurionPluginPackageReader.ExtractTo(package, Path.Combine(_tempDirectory, "unsafe"), TestExtractionBudget, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证安全条目名判定不误伤常规包内路径
    /// </summary>
    [Test]
    public async Task IsSafeEntryName_RegularPackagePaths_Accepted()
    {
        await Assert.That(FurionPluginPackageReader.IsSafeEntryName("furion-plugin.json")).IsTrue();
        await Assert.That(FurionPluginPackageReader.IsSafeEntryName("wwwroot/_next/static/chunk-1.js")).IsTrue();
        await Assert.That(FurionPluginPackageReader.IsSafeEntryName("empty/")).IsTrue();
        await Assert.That(FurionPluginPackageReader.IsSafeEntryName("lib/Furion.Plugin.Demo.dll")).IsTrue();
        await Assert.That(FurionPluginPackageReader.IsSafeEntryName("nullify.json")).IsTrue();
        await Assert.That(FurionPluginPackageReader.IsSafeEntryName("comms.txt")).IsTrue();
        await Assert.That(FurionPluginPackageReader.IsSafeEntryName("auxiliary.md")).IsTrue();
        await Assert.That(FurionPluginPackageReader.IsSafeEntryName("plugins/COM100.dll")).IsTrue();
        await Assert.That(FurionPluginPackageReader.IsSafeEntryName(" ")).IsFalse();
    }

    /// <summary>
    /// 验证条目数超过上限按包非法拒绝且不落盘
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExtractTo_TooManyEntries_RejectsInvalidPackage(CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (var index = 0; index <= FurionPluginPackageReader.MaxEntryCount; index++)
            {
                archive.CreateEntry($"f{index}.txt");
            }
        }

        stream.Position = 0;
        var destination = Path.Combine(_tempDirectory, "many");

        var exception = (await Assert.That(() => FurionPluginPackageReader.ExtractTo(stream, destination, TestExtractionBudget, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        await Assert.That(Directory.Exists(destination)).IsFalse();
    }

    /// <summary>
    /// 验证符号链接属性条目按包非法拒绝且不落盘
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ExtractTo_SymlinkEntryAttribute_IsRejected(CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("link.txt");
            entry.ExternalAttributes = unchecked((int)0xA1FF0000);
            using var writer = new StreamWriter(entry.Open());
            writer.Write("../../outside.txt");
        }

        stream.Position = 0;
        var destination = Path.Combine(_tempDirectory, "symlink");

        var exception = (await Assert.That(() => FurionPluginPackageReader.ExtractTo(stream, destination, TestExtractionBudget, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        await Assert.That(File.Exists(Path.Combine(destination, "link.txt"))).IsFalse();
    }

    /// <summary>
    /// 验证清单重复键按最后取值判定
    /// </summary>
    [Test]
    public async Task Parse_DuplicateKeys_LastValueWins()
    {
        var json = """{ "id": "first", "id": "second", "name": "demo", "version": "1.0.0", "entry": "first.dll" }""";

        var manifest = FurionPluginManifestParser.Parse(json);

        await Assert.That(manifest.Id).IsEqualTo("second");
    }

    /// <summary>
    /// 验证超深 JSON 一律按包非法拒绝
    /// </summary>
    [Test]
    public async Task Parse_ExcessiveJsonDepth_ThrowsPackageException()
    {
        var json = new string('[', 512) + new string(']', 512);

        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse(json)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        await Assert.That(exception.Message).Contains("Invalid furion-plugin.json JSON");
    }

    /// <summary>
    /// 验证清单控制字符注入的确定语义
    /// </summary>
    [Test]
    public async Task Parse_ControlCharactersInFields_StayDeterministic()
    {
        var controlName = "demo\u0000\r\n\u001B[31m";
        var accepted = FurionPluginManifestParser.Parse(JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["id"] = "demo",
            ["name"] = controlName,
            ["version"] = "1.0.0",
            ["entry"] = "demo.dll"
        }));

        await Assert.That(accepted.Name).IsEqualTo(controlName);

        var rejected = (await Assert.That(() => FurionPluginManifestParser.Parse("""{ "id": "demo\u0000", "name": "demo", "version": "1.0.0", "entry": "demo\u0000.dll" }""")).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(rejected.Code).IsEqualTo("plugin.package.invalid_manifest");
    }

    /// <summary>
    /// 验证签名后的清单字段被篡改一律验签失败
    /// </summary>
    [Test]
    public async Task Verify_SignedManifestFieldTampered_FailsClosed()
    {
        using var rsa = RSA.Create(2048);
        var publicKey = Convert.ToBase64String(rsa.ExportSubjectPublicKeyInfo());
        var fingerprint = Convert.ToHexString(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()));
        const string manifestJson = """{ "id": "demo", "name": "demo", "version": "1.0.0", "entry": "demo.dll", "endpoints": [{ "method": "GET", "path": "/list", "text": "x", "anonymous": false }] }""";
        var canonical = s_signature.CreateCanonicalManifestJson(manifestJson, IFurionPackageSignature.CurrentVersion);
        var entryHash = new string('A', 64);
        var payload = Encoding.UTF8.GetBytes(s_signature.CreateSignaturePayload(canonical, entryHash));
        var value = Convert.ToBase64String(rsa.SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

        await Assert.That(s_signature.Verify(Signed(publicKey, fingerprint, value), canonical, entryHash)).IsTrue();

        var flipped = s_signature.CreateCanonicalManifestJson(manifestJson.Replace("\"anonymous\": false", "\"anonymous\": true", StringComparison.Ordinal), IFurionPackageSignature.CurrentVersion);
        await Assert.That(s_signature.Verify(Signed(publicKey, fingerprint, value), flipped, entryHash)).IsFalse();
        await Assert.That(s_signature.Verify(Signed(publicKey, fingerprint, value), canonical, new string('B', 64))).IsFalse();
        await Assert.That(s_signature.Verify(Signed(publicKey, new string('0', 64), value), canonical, entryHash)).IsFalse();
        await Assert.That(s_signature.Verify(Signed(publicKey, fingerprint, value, "RSA-SHA1"), canonical, entryHash)).IsFalse();
        await Assert.That(s_signature.Verify(Signed(publicKey, fingerprint, "not base64"), canonical, entryHash)).IsFalse();
    }

    /// <summary>
    /// 验证失败消息不泄露内部路径与堆栈
    /// </summary>
    [Test]
    public async Task ParseFailureMessages_DoNotLeakInternalPathsOrStacks()
    {
        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse("{")).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Message).DoesNotContain(AppContext.BaseDirectory);
        await Assert.That(exception.Message).DoesNotContain("   at ");
        await Assert.That(exception.Message).DoesNotContain("Exception:");
    }

    /// <summary>
    /// 构建作者签名
    /// </summary>
    /// <param name="publicKey">公钥 Base64</param>
    /// <param name="fingerprint">公钥指纹</param>
    /// <param name="value">签名值 Base64</param>
    /// <param name="algorithm">算法名，默认 IFurionPackageSignature.AlgorithmName</param>
    /// <returns>作者签名</returns>
    private static FurionPluginSignature Signed(string publicKey, string fingerprint, string value, string algorithm = IFurionPackageSignature.AlgorithmName) => new()
    {
        Algorithm = algorithm,
        Fingerprint = fingerprint,
        Signer = "tester",
        SignedAtUtc = DateTimeOffset.UnixEpoch,
        PublicKey = publicKey,
        Value = value
    };

    /// <summary>
    /// 验证匿名与权限声明冲突在装包期失败关闭
    /// </summary>
    [Test]
    public async Task Parse_AnonymousWithPermissionDeclaration_RejectsInvalidManifest()
    {
        var json = """{ "id": "demo", "name": "demo", "version": "1.0.0", "entry": "demo.dll", "endpoints": [{ "method": "GET", "path": "/list", "text": "x", "anonymous": true, "permission": "demo.read" }] }""";

        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse(json)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");
        var details = (await Assert.That(exception.Details).IsAssignableTo<IReadOnlyList<string>>())!;
        await Assert.That(details).Contains(detail => detail.Contains("cannot declare both 'anonymous' and 'permission'", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证空权限串不构成匿名冲突
    /// </summary>
    [Test]
    public async Task Parse_AnonymousWithEmptyPermission_Accepted()
    {
        var json = """{ "id": "demo", "name": "demo", "version": "1.0.0", "entry": "demo.dll", "endpoints": [{ "method": "GET", "path": "/list", "text": "x", "anonymous": true, "permission": "" }] }""";

        var manifest = FurionPluginManifestParser.Parse(json);

        await Assert.That(manifest.Endpoints[0].Anonymous).IsTrue();
    }

    /// <summary>
    /// 验证清单路径含非法路由模板时按端点异常拒绝
    /// </summary>
    [Test]
    public async Task Compile_InvalidRoutePatternPath_ThrowsEndpointException()
    {
        var provider = new ServiceCollection().BuildServiceProvider();
        var declaration = new FurionPluginEndpoint { Method = "GET", Path = "/{broken", Handler = "RouteFixtures:ReturnString" };

        var exception = (await Assert.That(() => FurionDeclarativeEndpointFactory.Create("demo", declaration, typeof(RouteFixtures).Assembly, provider)).ThrowsExactly<FurionPluginEndpointException>())!;

        await Assert.That(exception.Code).IsEqualTo("endpoint.operation_failed");
    }

    /// <summary>
    /// 验证清单表单路径含非法路由模板时按端点异常拒绝
    /// </summary>
    [Test]
    public async Task Compile_EndpointFileWithInvalidRoutePatternPath_ThrowsEndpointException()
    {
        var provider = new ServiceCollection().BuildServiceProvider();
        var declaration = new FurionPluginEndpoint { Method = "GET", Path = "/a{id", Text = "x" };

        var exception = (await Assert.That(() => FurionDeclarativeEndpointFactory.Create("demo", declaration, null, provider)).ThrowsExactly<FurionPluginEndpointException>())!;

        await Assert.That(exception.Code).IsEqualTo("endpoint.operation_failed");
    }

    /// <summary>
    /// 构建中央目录谎报未压缩大小的包
    /// </summary>
    /// <param name="entryName">条目名</param>
    /// <param name="actualBytes">真实字节数</param>
    /// <param name="declaredSize">谎报的未压缩字节数</param>
    /// <returns>包流</returns>
    private static MemoryStream LyingSizePackage(string entryName, int actualBytes, uint declaredSize)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = zip.CreateEntry(entryName, CompressionLevel.NoCompression).Open();
            entry.Write(new byte[actualBytes]);
        }

        var bytes = stream.ToArray();
        var end = FindEndOfCentralDirectory(bytes);
        var count = BitConverter.ToUInt16(bytes, end + 10);
        var cursor = (int)BitConverter.ToUInt32(bytes, end + 16);
        for (var index = 0; index < count; index++)
        {
            var nameLength = BitConverter.ToUInt16(bytes, cursor + 28);
            var extraLength = BitConverter.ToUInt16(bytes, cursor + 30);
            var commentLength = BitConverter.ToUInt16(bytes, cursor + 32);
            var local = (int)BitConverter.ToUInt32(bytes, cursor + 42);
            BitConverter.GetBytes(declaredSize).CopyTo(bytes, cursor + 24);
            BitConverter.GetBytes(declaredSize).CopyTo(bytes, local + 22);
            cursor += 46 + nameLength + extraLength + commentLength;
        }

        return new MemoryStream(bytes);
    }

    /// <summary>
    /// 定位中央目录结束记录
    /// </summary>
    /// <param name="bytes">归档字节</param>
    /// <returns>结束记录偏移</returns>
    /// <exception cref="InvalidOperationException">未找到结束记录时抛出</exception>
    private static int FindEndOfCentralDirectory(byte[] bytes)
    {
        for (var index = bytes.Length - 22; index >= 0; index--)
        {
            if (bytes[index] == 0x50 && bytes[index + 1] == 0x4B && bytes[index + 2] == 0x05 && bytes[index + 3] == 0x06)
            {
                return index;
            }
        }

        throw new InvalidOperationException("End of central directory record was not found.");
    }
}
