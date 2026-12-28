// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

extern alias FurionPack;
using Furion.Plugins.Manifest;
using FurionPack::Furion.Pack;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Furion.Tests;

/// <summary>
/// 打包引擎端到端测试
/// </summary>
/// <remarks>
/// 用 FurionPacker 产出真实 .fpkg，再交给大脑读侧消费。
/// 覆盖清单读取、解包落地、宿主程序集剔除、符号策略与签名验签。
/// </remarks>
public sealed class FurionPackerEndToEndTests : IDisposable
{
    /// <summary>
    /// 解包预算
    /// </summary>
    private const long ExtractionBudget = 64 * 1024 * 1024;

    /// <summary>
    /// 入口程序集条目名
    /// </summary>
    private const string EntryName = "DemoPlugin.dll";

    /// <summary>
    /// 驼峰序列化选项
    /// </summary>
    private static readonly JsonSerializerOptions s_camelOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>
    /// 真实插件入口程序集路径
    /// </summary>
    /// <remarks>
    /// Furion.TestPlugin 引用 Furion.Abstractions 并实现 IFurionPlugin，由 CopyFixtureOutput 复制到测试输出目录。
    /// 入口程序集必须是真实形态，打包期入口校验才能按产品语义放行。
    /// </remarks>
    private static string RealEntryDllPath => Path.Combine(AppContext.BaseDirectory, "Furion.TestPlugin.dll");

    /// <summary>
    /// 工作临时目录
    /// </summary>
    private readonly string _work = TestHelpers.CreateTempDirectory();

    /// <inheritdoc />
    public void Dispose() => TestHelpers.TryDeleteDirectory(_work);

    /// <summary>
    /// 验证未签名包可读取、解包并剔除宿主程序集与 XML
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_UnsignedPackage_BrainReaderConsumesAndExcludesBrainFiles(CancellationToken cancellationToken)
    {
        var stage = CreateStage("pack-e2e", withBrainAssemblies: true, withSymbols: true);
        var output = NewOutputPath();

        var result = await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = output
        }, cancellationToken);

        await Assert.That(result.Signed).IsFalse();
        await Assert.That(result.PluginId).IsEqualTo("pack-e2e");

        using (var archive = ZipFile.OpenRead(output))
        {
            var names = archive.Entries.Select(static entry => entry.FullName).ToHashSet(StringComparer.Ordinal);
            await Assert.That(names).Contains("furion-plugin.json");
            await Assert.That(names).Contains(EntryName);
            await Assert.That(names).Contains("DemoPlugin.pdb");
            await Assert.That(names).DoesNotContain("Furion.Abstractions.dll");
            await Assert.That(names).DoesNotContain("Furion.dll");
            await Assert.That(names).DoesNotContain("Furion.Hosting.dll");
            await Assert.That(names).DoesNotContain("Furion.Hosting.pdb");
            await Assert.That(names).DoesNotContain("DemoPlugin.xml");
        }

        using (var readStream = File.OpenRead(output))
        {
            var manifest = FurionPluginPackageReader.ReadManifest(readStream);
            await Assert.That(manifest.Id).IsEqualTo("pack-e2e");
            await Assert.That(manifest.Entry).IsEqualTo(EntryName);
        }

        var destination = NewDirectory("dest");
        using (var extractStream = File.OpenRead(output))
        {
            FurionPluginPackageReader.ExtractTo(extractStream, destination, ExtractionBudget, cancellationToken);
        }

        await Assert.That(File.Exists(Path.Combine(destination, EntryName))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(destination, "furion-plugin.json"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(destination, "Furion.Abstractions.dll"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(destination, "Furion.dll"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(destination, "Furion.Hosting.dll"))).IsFalse();
    }

    /// <summary>
    /// 验证进程型插件包携带运行时配置文件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_ProcessPlugin_IncludesRuntimeConfig(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-pack-process");
        File.WriteAllText(Path.Combine(stage, "furion-plugin.json"), """
        {
          "id": "pack-process",
          "name": "pack-process",
          "version": "1.0.0",
          "shape": "process",
          "process": {
            "command": ["dotnet", "DemoPlugin.dll"]
          }
        }
        """);
        File.Copy(RealEntryDllPath, Path.Combine(stage, EntryName), overwrite: true);
        File.WriteAllText(Path.Combine(stage, "DemoPlugin.runtimeconfig.json"), "{}");

        var output = NewOutputPath();
        await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = output
        }, cancellationToken);

        using var archive = ZipFile.OpenRead(output);
        var names = archive.Entries.Select(static entry => entry.FullName).ToHashSet(StringComparer.Ordinal);
        await Assert.That(names).Contains("DemoPlugin.runtimeconfig.json");
        await Assert.That(names).Contains("furion-plugin.json");
        await Assert.That(names).DoesNotContain("Furion.dll");
    }

    /// <summary>
    /// 验证签名包读出签名，原文验签为真、篡改后为假
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_SignedPackage_BrainReaderReadsSignatureAndContractVerifies(CancellationToken cancellationToken)
    {
        var stage = CreateStage("pack-sign");
        var output = NewOutputPath();
        using var key = RSA.Create(2048);
        var signedAt = new DateTimeOffset(2026, 9, 16, 3, 0, 0, TimeSpan.Zero);

        var result = await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = output,
            AuthorPrivateKey = key,
            Signer = "百小僧 <admin@furion.local>",
            SignedAtUtc = signedAt,
            SignatureVersion = IFurionPackageSignature.CurrentVersion
        }, cancellationToken);

        await Assert.That(result.Signed).IsTrue();
        await Assert.That(result.Fingerprint).IsNotNull();

        using var archive = ZipFile.OpenRead(output);

        var manifestEntry = archive.GetEntry("furion-plugin.json") ?? throw new InvalidOperationException("furion-plugin.json missing.");
        using (var reader = new StreamReader(manifestEntry.Open(), new UTF8Encoding(false)))
        {
            var packagedManifest = await reader.ReadToEndAsync(cancellationToken);

            var signer = new FurionPackageSignatureProtocol();
            var canonical = signer.CreateCanonicalManifestJson(packagedManifest, IFurionPackageSignature.CurrentVersion);

            var entryEntry = archive.GetEntry(EntryName) ?? throw new InvalidOperationException("entry missing.");
            await using var entryStream = entryEntry.Open();
            var entrySha = await signer.ComputeEntrySha256HexAsync(entryStream, cancellationToken);

            using var readStream = File.OpenRead(output);
            var manifest = FurionPluginPackageReader.ReadManifest(readStream);
            await Assert.That(manifest.Signature).IsNotNull();
            await Assert.That(manifest.Signature!.Algorithm).IsEqualTo(IFurionPackageSignature.AlgorithmName);
            await Assert.That(manifest.Signature.Version).IsEqualTo(IFurionPackageSignature.CurrentVersion);
            await Assert.That(manifest.Signature.Signer).IsEqualTo("百小僧 <admin@furion.local>");
            await Assert.That(manifest.Signature.SignedAtUtc).IsEqualTo(signedAt);
            await Assert.That(manifest.Signature.Fingerprint).IsEqualTo(result.Fingerprint);
            await Assert.That(signer.Verify(manifest.Signature, canonical, entrySha)).IsTrue();

            var tampered = JsonNode.Parse(packagedManifest)!.AsObject();
            tampered["name"] = "tampered-name";
            var tamperedCanonical = signer.CreateCanonicalManifestJson(tampered.ToJsonString(), IFurionPackageSignature.CurrentVersion);
            await Assert.That(signer.Verify(manifest.Signature, tamperedCanonical, entrySha)).IsFalse();
        }
    }

    /// <summary>
    /// 验证未签名包不能覆盖已签名包
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_UnsignedOverSignedOutput_Rejected(CancellationToken cancellationToken)
    {
        var stage = CreateStage("pack-downgrade");
        var output = NewOutputPath();
        using var key = RSA.Create(2048);
        await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = output,
            AuthorPrivateKey = key,
            Signer = "百小僧 <admin@furion.local>",
            SignedAtUtc = new DateTimeOffset(2026, 9, 16, 3, 0, 0, TimeSpan.Zero),
            SignatureVersion = IFurionPackageSignature.CurrentVersion
        }, cancellationToken);

        var exception = (await Assert.That(async () => await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = output
        }, cancellationToken)).ThrowsExactly<FurionPackException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionPackCodes.IoOutputOverwritesSource);
    }

    /// <summary>
    /// 验证低于 2048 位的作者私钥在打包期被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_WeakRsaKey_Rejected(CancellationToken cancellationToken)
    {
        var stage = CreateStage("pack-weak-key");
        var output = NewOutputPath();
        using var weak = RSA.Create(1024);

        var error = (await Assert.That(async () => await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = output,
            AuthorPrivateKey = weak,
            Signer = "百小僧 <admin@furion.local>",
            SignatureVersion = IFurionPackageSignature.CurrentVersion
        }, cancellationToken)).ThrowsExactly<FurionPackException>())!;

        await Assert.That(error.Code).IsEqualTo(FurionPackCodes.SigningKeyInvalid);
        await Assert.That(error.Message).Contains("2048");
    }

    /// <summary>
    /// 验证旧签名方案版本在打包期被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_LegacySignatureVersion_Rejected(CancellationToken cancellationToken)
    {
        var stage = CreateStage("pack-legacy-signature");
        var output = NewOutputPath();
        using var key = RSA.Create(2048);

        var error = (await Assert.That(async () => await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = output,
            AuthorPrivateKey = key,
            Signer = "tester",
            SignatureVersion = IFurionPackageSignature.CurrentVersion - 1
        }, cancellationToken)).ThrowsExactly<ArgumentOutOfRangeException>())!;

        await Assert.That(error.Message).Contains("Only signature scheme version");
        await Assert.That(File.Exists(output)).IsFalse();
    }

    /// <summary>
    /// 验证签名把包内容摘要写入清单且改动后不再匹配
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_SignedCurrentVersion_BindsPackageContentDigest(CancellationToken cancellationToken)
    {
        var stage = CreateStage("pack-digest", withSymbols: true);
        var output = NewOutputPath();
        using var key = RSA.Create(2048);

        await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = output,
            AuthorPrivateKey = key,
            Signer = "tester",
            SignatureVersion = IFurionPackageSignature.CurrentVersion
        }, cancellationToken);

        string packagedDigest;
        using (var archive = ZipFile.OpenRead(output))
        {
            using var readStream = File.OpenRead(output);
            var manifest = FurionPluginPackageReader.ReadManifest(readStream);
            await Assert.That(manifest.Signature!.Version).IsEqualTo(IFurionPackageSignature.CurrentVersion);
            await Assert.That(manifest.PackageSha256).IsNotNull();
            packagedDigest = manifest.PackageSha256!;

            var files = archive.Entries
                .Where(static entry => !string.IsNullOrEmpty(entry.Name) && !string.Equals(entry.FullName, "furion-plugin.json", StringComparison.OrdinalIgnoreCase))
                .Select(entry => new KeyValuePair<string, Func<CancellationToken, Task<Stream>>>(entry.FullName,
                    _ => Task.FromResult(entry.Open())))
                .ToArray();
            var digest = await FurionPackageEntryDigest.ComputePackageAsync(files, cancellationToken);
            await Assert.That(manifest.PackageSha256!.ToUpperInvariant()).IsEqualTo(digest.ToUpperInvariant());
        }

        using (var archive = ZipFile.Open(output, ZipArchiveMode.Update))
        {
            var pdb = archive.GetEntry("DemoPlugin.pdb") ?? throw new InvalidOperationException("DemoPlugin.pdb missing.");
            using var writer = new StreamWriter(pdb.Open(), new UTF8Encoding(false));
            writer.Write("tampered");
        }

        using (var archive = ZipFile.OpenRead(output))
        {
            var files = archive.Entries
                .Where(static entry => !string.IsNullOrEmpty(entry.Name) && !string.Equals(entry.FullName, "furion-plugin.json", StringComparison.OrdinalIgnoreCase))
                .Select(entry => new KeyValuePair<string, Func<CancellationToken, Task<Stream>>>(entry.FullName,
                    _ => Task.FromResult(entry.Open())))
                .ToArray();
            var digest = await FurionPackageEntryDigest.ComputePackageAsync(files, cancellationToken);
            await Assert.That(digest).IsNotEqualTo(packagedDigest);
        }
    }

    /// <summary>
    /// 验证符号文件与 XML 文档按选项携带或剔除
    /// </summary>
    [Test]
    public async Task PackAsync_SymbolsAndDocs_FollowOptions()
    {
        var withSymbols = await PackAndList(CreateStage("pack-symbols", withSymbols: true));
        await Assert.That(withSymbols).Contains("DemoPlugin.pdb");

        var withoutSymbols = await PackAndList(CreateStage("pack-no-symbols", withSymbols: true), includeSymbols: false);
        await Assert.That(withoutSymbols).DoesNotContain("DemoPlugin.pdb");

        var withDocs = await PackAndList(CreateStage("pack-docs", withDocs: true), includeXmlDocs: true);
        await Assert.That(withDocs).Contains("DemoPlugin.xml");
    }

    /// <summary>
    /// 验证默认剔除 XML 文档时给出警告
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_XmlDocsExcluded_EmitsWarning(CancellationToken cancellationToken)
    {
        var stage = CreateStage("pack-xml-warning", withDocs: true);
        var output = NewOutputPath();

        var result = await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = output
        }, cancellationToken);

        await Assert.That(result.Warnings).IsNotNull();
        await Assert.That(result.Warnings).Contains(static warning => warning.Contains("XML documentation", StringComparison.Ordinal));
        using var archive = ZipFile.OpenRead(output);
        await Assert.That(archive.Entries).DoesNotContain(static entry => entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 验证暂存目录缺少清单时抛出打包异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_MissingManifest_ThrowsPackException(CancellationToken cancellationToken)
    {
        var empty = NewDirectory("empty");
        await Assert.That(async () => await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = empty,
            OutputPath = NewOutputPath()
        }, cancellationToken)).ThrowsExactly<FurionPackException>();
    }

    /// <summary>
    /// 验证入口程序集没有 <c>IFurionPlugin</c> 时仍可打包
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_EntryWithoutPluginType_Succeeds(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-module-only");
        var entrySource = Path.Combine(AppContext.BaseDirectory, "_plugin-staging", "http-client-plugin", "Furion.Tests.HttpClientPlugin.dll");
        File.Copy(entrySource, Path.Combine(stage, EntryName), overwrite: true);
        var manifest = TestHelpers.Manifest("module-only-plugin", entry: EntryName);
        File.WriteAllText(Path.Combine(stage, "furion-plugin.json"), JsonSerializer.Serialize(manifest, s_camelOptions));
        var output = NewOutputPath();

        await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = output
        }, cancellationToken);

        await Assert.That(File.Exists(output)).IsTrue();
    }

    /// <summary>
    /// 验证签名时声明入口在暂存目录缺失会抛出打包异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_SignedButEntryMissing_ThrowsPackException(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("missing-entry");
        var manifest = TestHelpers.Manifest("pack-missing-entry", entry: EntryName);
        await File.WriteAllTextAsync(
            Path.Combine(stage, "furion-plugin.json"),
            JsonSerializer.Serialize(manifest, s_camelOptions),
            cancellationToken);
        using var key = RSA.Create(2048);

        await Assert.That(async () => await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = NewOutputPath(),
            AuthorPrivateKey = key,
            Signer = "tester"
        }, cancellationToken)).ThrowsExactly<FurionPackException>();
    }

    /// <summary>
    /// 验证清单入口声明逃逸源目录时打包拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_EntryEscapesSource_Throws(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("entry-escape");
        var outsideName = "outside-" + Guid.NewGuid().ToString("N") + ".dll";
        await File.WriteAllBytesAsync(Path.Combine(_work, outsideName), [0x01, 0x02], cancellationToken);
        var manifest = TestHelpers.Manifest("pack-entry-escape", entry: "../" + outsideName);
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), JsonSerializer.Serialize(manifest, s_camelOptions), cancellationToken);
        using var key = RSA.Create(2048);

        await Assert.That(async () => await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = NewOutputPath(),
            AuthorPrivateKey = key,
            Signer = "tester"
        }, cancellationToken)).ThrowsExactly<FurionPackException>();
    }

    /// <summary>
    /// 验证清单引用的端点文件大小写不一致时打包拒绝
    /// </summary>
    /// <remarks>
    /// 包内条目按大小写敏感比较，文件名必须与清单声明完全一致。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_EndpointFileCaseMismatch_Rejected(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-case-file");
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), """
        {
          "id": "pack-case-file",
          "name": "pack-case-file",
          "version": "1.0.0",
          "entry": "DemoPlugin.dll",
          "endpoints": [
            { "method": "GET", "path": "/logo.png", "file": "Logo.png", "anonymous": true }
          ]
        }
        """, cancellationToken);
        File.Copy(RealEntryDllPath, Path.Combine(stage, EntryName), overwrite: true);
        await File.WriteAllTextAsync(Path.Combine(stage, "logo.png"), "logo", cancellationToken);

        var exception = (await Assert.That(async () => await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = NewOutputPath()
        }, cancellationToken)).ThrowsExactly<FurionPackException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionPackCodes.PackageEndpointFileMissing);
    }

    /// <summary>
    /// 验证清单声明的图标在暂存目录缺失时打包拒绝
    /// </summary>
    /// <remarks>
    /// 图标相对插件安装目录，缺失时管理界面无法显示图标。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_IconMissing_ThrowsPackException(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("missing-icon");
        await WriteManifestWithIconAsync(stage, "pack-missing-icon");
        File.Copy(RealEntryDllPath, Path.Combine(stage, EntryName), overwrite: true);

        await Assert.That(async () => await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = NewOutputPath()
        }, cancellationToken)).ThrowsExactly<FurionPackException>();
    }

    /// <summary>
    /// 验证清单声明的前端入口页缺失时打包期拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_MissingFrontendEntry_Rejected(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-frontend-missing");
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), $$"""
        {
          "id": "pack-frontend-missing",
          "name": "pack-frontend-missing",
          "version": "1.0.0",
          "entry": "{{EntryName}}",
          "frontend": { "path": "wwwroot", "entry": "index.html" }
        }
        """, cancellationToken);
        File.Copy(RealEntryDllPath, Path.Combine(stage, EntryName), overwrite: true);

        var exception = (await Assert.That(async () => await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = NewOutputPath()
        }, cancellationToken)).ThrowsExactly<FurionPackException>())!;

        await Assert.That(exception.Message).Contains("frontend entry");
    }

    /// <summary>
    /// 验证清单前端长期缓存与改写路径打包后保留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_FrontendPathLists_PreservedInManifest(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-frontend-immutable");
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), $$"""
        {
          "id": "pack-frontend-immutable",
          "name": "pack-frontend-immutable",
          "version": "1.0.0",
          "entry": "{{EntryName}}",
          "frontend": { "path": "wwwroot", "entry": "index.html", "immutablePaths": ["_next/static/"], "rewritePaths": ["/_next/"] }
        }
        """, cancellationToken);
        Directory.CreateDirectory(Path.Combine(stage, "wwwroot"));
        await File.WriteAllTextAsync(Path.Combine(stage, "wwwroot", "index.html"), "<html></html>", cancellationToken);
        File.Copy(RealEntryDllPath, Path.Combine(stage, EntryName), overwrite: true);

        var output = NewOutputPath();
        await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = output
        }, cancellationToken);

        using var stream = File.OpenRead(output);
        var manifest = FurionPluginPackageReader.ReadManifest(stream);
        await Assert.That(manifest.Frontend!.ImmutablePaths).IsEquivalentTo(["_next/static/"]);
        await Assert.That(manifest.Frontend.RewritePaths).IsEquivalentTo(["/_next/"]);
    }

    /// <summary>
    /// 验证进程型插件的包内启动命令缺失时打包期拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_MissingProcessCommand_Rejected(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-process-missing");
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), """
        {
          "id": "pack-process-missing",
          "name": "pack-process-missing",
          "version": "1.0.0",
          "shape": "process",
          "process": { "command": [ "bin/app" ] }
        }
        """, cancellationToken);

        var exception = (await Assert.That(async () => await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = NewOutputPath()
        }, cancellationToken)).ThrowsExactly<FurionPackException>())!;

        await Assert.That(exception.Message).Contains("process command");
    }

    /// <summary>
    /// 验证 Node 进程脚本缺失时打包期拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_MissingNodeScript_Rejected(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-node-missing");
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), """
        {
          "id": "pack-node-missing",
          "name": "pack-node-missing",
          "version": "1.0.0",
          "shape": "process",
          "process": { "command": ["node", "server.js"] }
        }
        """, cancellationToken);

        var exception = (await Assert.That(async () => await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = NewOutputPath()
        }, cancellationToken)).ThrowsExactly<FurionPackException>())!;

        await Assert.That(exception.Message).Contains("server.js");
    }

    /// <summary>
    /// 验证图标随包携带且清单往返保留图标与主页
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_IconAndHomepage_AreCarriedAndPreserved(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("with-icon");
        await WriteManifestWithIconAsync(stage, "pack-with-icon");
        File.Copy(RealEntryDllPath, Path.Combine(stage, EntryName), overwrite: true);
        var iconDirectory = Path.Combine(stage, "assets");
        Directory.CreateDirectory(iconDirectory);
        Directory.CreateDirectory(Path.Combine(stage, "wwwroot"));
        await File.WriteAllTextAsync(Path.Combine(stage, "wwwroot", "index.html"), "<!doctype html><title>demo</title>", cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(iconDirectory, "icon.svg"), "<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>", cancellationToken);

        var output = NewOutputPath();
        await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = output
        }, cancellationToken);

        using (var readStream = File.OpenRead(output))
        {
            var manifest = FurionPluginPackageReader.ReadManifest(readStream);
            await Assert.That(manifest.Icon).IsEqualTo("assets/icon.svg");
            await Assert.That(manifest.Homepage).IsEqualTo("https://example.com/demo");
        }

        using var archive = ZipFile.OpenRead(output);
        await Assert.That(archive.Entries.Select(static entry => entry.FullName)).Contains("assets/icon.svg");
    }

    /// <summary>
    /// 写入声明图标与主页的清单
    /// </summary>
    /// <param name="stage">暂存目录</param>
    /// <param name="id">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static Task WriteManifestWithIconAsync(string stage, string id, CancellationToken cancellationToken = default)
    {
        var manifest = new FurionPluginManifest
        {
            Id = id,
            Name = id,
            Version = "1.0.0",
            Entry = EntryName,
            Homepage = "https://example.com/demo",
            Icon = "assets/icon.svg",
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        return File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), JsonSerializer.Serialize(manifest, s_camelOptions), cancellationToken);
    }

    /// <summary>
    /// 创建暂存目录并写入清单与入口程序集
    /// </summary>
    /// <param name="id">插件标识</param>
    /// <param name="withBrainAssemblies">是否放置应被剔除的宿主程序集占位文件，默认假</param>
    /// <param name="withSymbols">是否放置入口符号文件，默认假</param>
    /// <param name="withDocs">是否放置入口 XML 文档，默认假</param>
    /// <returns>暂存目录绝对路径</returns>
    private string CreateStage(string id, bool withBrainAssemblies = false, bool withSymbols = false, bool withDocs = false)
    {
        var stage = NewDirectory("stage-" + id);
        var manifest = TestHelpers.Manifest(id, entry: EntryName);
        File.WriteAllText(Path.Combine(stage, "furion-plugin.json"), JsonSerializer.Serialize(manifest, s_camelOptions));
        File.Copy(RealEntryDllPath, Path.Combine(stage, EntryName), overwrite: true);

        if (withBrainAssemblies)
        {
            File.WriteAllBytes(Path.Combine(stage, "Furion.Abstractions.dll"), [0x01, 0x02]);
            File.WriteAllBytes(Path.Combine(stage, "Furion.dll"), [0x03, 0x04]);
            File.WriteAllBytes(Path.Combine(stage, "Furion.Hosting.dll"), [0x05, 0x06]);
            File.WriteAllBytes(Path.Combine(stage, "Furion.Hosting.pdb"), [0x07, 0x08]);
        }

        if (withSymbols)
        {
            File.WriteAllBytes(Path.Combine(stage, "DemoPlugin.pdb"), [0x09, 0x09]);
        }

        if (withDocs)
        {
            File.WriteAllBytes(Path.Combine(stage, "DemoPlugin.xml"), [0x08, 0x08]);
        }

        return stage;
    }

    /// <summary>
    /// 打包并返回包内全部条目名
    /// </summary>
    /// <param name="stage">暂存目录</param>
    /// <param name="includeSymbols">是否携带符号文件，默认真</param>
    /// <param name="includeXmlDocs">是否携带 XML 文档，默认假</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>条目名集合</returns>
    private async Task<HashSet<string>> PackAndList(string stage, bool includeSymbols = true, bool includeXmlDocs = false, CancellationToken cancellationToken = default)
    {
        var output = NewOutputPath();
        await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = output,
            IncludeSymbols = includeSymbols,
            IncludeXmlDocs = includeXmlDocs
        }, cancellationToken);
        using var archive = ZipFile.OpenRead(output);
        return archive.Entries.Select(static entry => entry.FullName).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// 验证提供者插件保留声明拥有的共享契约程序集与符号
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_ProviderPackage_KeepsDeclaredContractAssemblies(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-provider");
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), $$"""
        {
          "id": "pack-provider",
          "name": "pack-provider",
          "version": "1.0.0",
          "entry": "{{EntryName}}",
          "sharedContracts": [ "Demo.Shared.Contracts" ]
        }
        """, cancellationToken);
        File.Copy(RealEntryDllPath, Path.Combine(stage, EntryName), overwrite: true);
        File.WriteAllBytes(Path.Combine(stage, "Demo.Shared.Contracts.dll"), [0x05, 0x06]);
        File.WriteAllBytes(Path.Combine(stage, "Demo.Shared.Contracts.pdb"), [0x07, 0x08]);
        var output = NewOutputPath();

        var result = await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = output
        }, cancellationToken);

        using var archive = ZipFile.OpenRead(output);
        var names = archive.Entries.Select(static entry => entry.FullName).ToHashSet(StringComparer.Ordinal);
        await Assert.That(names).Contains("Demo.Shared.Contracts.dll");
        await Assert.That(names).Contains("Demo.Shared.Contracts.pdb");
        await Assert.That(result.ExcludedProvidedAssemblies ?? []).DoesNotContain(static name => name == "Demo.Shared.Contracts");
    }

    /// <summary>
    /// 验证打包只剔除平台契约程序集而不猜测其他程序集
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_OnlyExcludesPlatformAssemblies(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-consumer");
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), $$"""
        {
          "id": "pack-consumer",
          "name": "pack-consumer",
          "version": "1.0.0",
          "entry": "{{EntryName}}"
        }
        """, cancellationToken);
        File.Copy(RealEntryDllPath, Path.Combine(stage, EntryName), overwrite: true);
        File.WriteAllBytes(Path.Combine(stage, "Demo.Shared.Contracts.dll"), [0x05, 0x06]);
        File.WriteAllBytes(Path.Combine(stage, "Demo.Shared.Contracts.pdb"), [0x07, 0x08]);
        File.WriteAllBytes(Path.Combine(stage, "Furion.Abstractions.dll"), [0x01, 0x02]);
        File.WriteAllBytes(Path.Combine(stage, "Furion.Hosting.dll"), [0x03, 0x04]);
        File.WriteAllBytes(Path.Combine(stage, "Furion.Hosting.pdb"), [0x05, 0x06]);
        File.WriteAllBytes(Path.Combine(stage, "Furion.Hosting.xml"), [0x07, 0x08]);
        var output = NewOutputPath();

        var result = await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = output,
            IncludeXmlDocs = true
        }, cancellationToken);

        using var archive = ZipFile.OpenRead(output);
        var names = archive.Entries.Select(static entry => entry.FullName).ToHashSet(StringComparer.Ordinal);
        await Assert.That(names).Contains(EntryName);
        await Assert.That(names).Contains("Demo.Shared.Contracts.dll");
        await Assert.That(names).Contains("Demo.Shared.Contracts.pdb");
        await Assert.That(names).DoesNotContain("Furion.Abstractions.dll");
        await Assert.That(names).DoesNotContain("Furion.Hosting.dll");
        await Assert.That(names).DoesNotContain("Furion.Hosting.pdb");
        await Assert.That(names).DoesNotContain("Furion.Hosting.xml");
        var excluded = (result.ExcludedProvidedAssemblies ?? []).ToHashSet(StringComparer.Ordinal);
        await Assert.That(excluded).Contains("Furion.Abstractions");
        await Assert.That(excluded).Contains("Furion.Hosting");
        await Assert.That(excluded).DoesNotContain("Demo.Shared.Contracts");
    }

    /// <summary>
    /// 验证同一源目录两次打包产出字节一致
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_SameSourceTwice_ProducesIdenticalBytes(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-reproducible");
        const string entryName = "Pack.Repro.dll";
        File.Copy(RealEntryDllPath, Path.Combine(stage, entryName), overwrite: true);
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), """
        {
          "id": "pack-repro",
          "name": "pack-repro",
          "version": "1.0.0",
          "entry": "Pack.Repro.dll"
        }
        """, cancellationToken);
        var first = NewOutputPath();
        var second = NewOutputPath();

        await new FurionPacker().PackAsync(new FurionPackOptions { SourceDirectory = stage, OutputPath = first }, cancellationToken);
        await new FurionPacker().PackAsync(new FurionPackOptions { SourceDirectory = stage, OutputPath = second }, cancellationToken);

        await Assert.That(await File.ReadAllBytesAsync(second, cancellationToken)).IsEquivalentTo(await File.ReadAllBytesAsync(first, cancellationToken), CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证输出在源目录内时旧包不会被再次打包
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_OutputInsideSource_DoesNotBundlePreviousPackage(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-output-inside");
        const string entryName = "Pack.OutputInside.dll";
        File.Copy(RealEntryDllPath, Path.Combine(stage, entryName), overwrite: true);
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), """
        {
          "id": "pack-output-inside",
          "name": "pack-output-inside",
          "version": "1.0.0",
          "entry": "Pack.OutputInside.dll"
        }
        """, cancellationToken);
        var first = Path.Combine(stage, "first.fpkg");
        var second = Path.Combine(stage, "second.fpkg");

        await new FurionPacker().PackAsync(new FurionPackOptions { SourceDirectory = stage, OutputPath = first }, cancellationToken);
        await new FurionPacker().PackAsync(new FurionPackOptions { SourceDirectory = stage, OutputPath = second }, cancellationToken);

        using var archive = ZipFile.OpenRead(second);
        await Assert.That(archive.Entries).DoesNotContain(static entry => entry.FullName.EndsWith(".fpkg", StringComparison.OrdinalIgnoreCase));
        await Assert.That(await File.ReadAllBytesAsync(second, cancellationToken)).IsEquivalentTo(await File.ReadAllBytesAsync(first, cancellationToken), CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证打包自动生成目标版本、随包依赖与目标框架
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_GeneratesTargetFurionVersionNuGetPackagesAndTargetFrameworks(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-generated");
        const string entryName = "Pack.Generated.dll";
        File.Copy(RealEntryDllPath, Path.Combine(stage, entryName), overwrite: true);
        await File.WriteAllTextAsync(Path.Combine(stage, "Pack.Generated.deps.json"), """
        {
          "libraries": {
            "Newtonsoft.Json/13.0.3": { "type": "package" },
            "Furion.Abstractions/6.0.0-preview.1": { "type": "package" },
            "Furion.Hosting/6.0.0-preview.1": { "type": "package" },
            "Acme.Toolkit/2.1.0": { "type": "package" },
            "Acme.DevOnly/1.0.0": { "type": "package" },
            "Pack.Generated/1.0.0": { "type": "project" }
          },
          "targets": {
            "net11.0": {
              "Newtonsoft.Json/13.0.3": { "runtime": { "lib/net11.0/Newtonsoft.Json.dll": {} } },
              "Furion.Abstractions/6.0.0-preview.1": { "runtime": { "lib/net11.0/Furion.Abstractions.dll": {} } },
              "Furion.Hosting/6.0.0-preview.1": { "runtime": { "lib/net11.0/Furion.Hosting.dll": {} } },
              "Acme.Toolkit/2.1.0": { "runtime": { "lib/net11.0/Acme.Toolkit.dll": {} } },
              "Acme.DevOnly/1.0.0": { "runtime": { "lib/net11.0/Acme.DevOnly.dll": {} } }
            }
          }
        }
        """, cancellationToken);
        File.WriteAllBytes(Path.Combine(stage, "Newtonsoft.Json.dll"), [0x01]);
        File.WriteAllBytes(Path.Combine(stage, "Acme.Toolkit.dll"), [0x02]);
        Directory.CreateDirectory(Path.Combine(stage, "lib", "net11.0"));
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), """
        {
          "id": "pack-generated",
          "name": "pack-generated",
          "version": "1.0.0",
          "entry": "Pack.Generated.dll"
        }
        """, cancellationToken);
        var output = NewOutputPath();

        await new FurionPacker().PackAsync(new FurionPackOptions { SourceDirectory = stage, OutputPath = output }, cancellationToken);

        using var archive = ZipFile.OpenRead(output);
        using var reader = new StreamReader(archive.GetEntry("furion-plugin.json")!.Open());
        var manifest = JsonNode.Parse(await reader.ReadToEndAsync(cancellationToken))!.AsObject();

        await Assert.That(manifest["targetFurionVersion"]!.GetValue<string>()).IsEqualTo("6");
        var packages = manifest["nugetPackages"]!.AsObject();
        await Assert.That(packages["Acme.Toolkit"]!.GetValue<string>()).IsEqualTo("2.1.0");
        await Assert.That(packages["Newtonsoft.Json"]!.GetValue<string>()).IsEqualTo("13.0.3");
        await Assert.That(packages.ContainsKey("Furion.Hosting")).IsFalse();
        await Assert.That(packages.ContainsKey("Acme.DevOnly")).IsFalse();
        await Assert.That(manifest["targetFrameworks"]!.AsArray().Select(static node => node!.GetValue<string>())).IsEquivalentTo(["net11.0"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证从 publish 目录打包时按入口程序集推导目标框架
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_PublishDirectory_DerivesTargetFrameworkFromEntry(CancellationToken cancellationToken)
    {
        var stage = Path.Combine(NewDirectory("stage-publish"), "publish");
        Directory.CreateDirectory(stage);
        File.Copy(RealEntryDllPath, Path.Combine(stage, "Furion.TestPlugin.dll"), overwrite: true);
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), """
        {
          "id": "pack-publish",
          "name": "pack-publish",
          "version": "1.0.0",
          "entry": "Furion.TestPlugin.dll"
        }
        """, cancellationToken);
        var output = NewOutputPath();

        await new FurionPacker().PackAsync(new FurionPackOptions { SourceDirectory = stage, OutputPath = output }, cancellationToken);

        using var archive = ZipFile.OpenRead(output);
        using var reader = new StreamReader(archive.GetEntry("furion-plugin.json")!.Open());
        var manifest = JsonNode.Parse(await reader.ReadToEndAsync(cancellationToken))!.AsObject();

        await Assert.That(manifest["targetFrameworks"]!.AsArray().Select(static node => node!.GetValue<string>())).IsEquivalentTo(["net11.0"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证声明入口程序集但暂存目录不携带时拒绝打包
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_DeclaredEntryNotStaged_Rejected(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-missing-entry");
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), """
        {
          "id": "pack-missing-entry",
          "name": "pack-missing-entry",
          "version": "1.0.0",
          "entry": "Ghost.dll"
        }
        """, cancellationToken);
        var output = NewOutputPath();

        var exception = (await Assert.That(async () => await new FurionPacker().PackAsync(new FurionPackOptions { SourceDirectory = stage, OutputPath = output }, cancellationToken)).ThrowsExactly<FurionPackException>())!;

        await Assert.That(exception.Message).Contains("Ghost.dll");
    }

    /// <summary>
    /// 验证清单不符合契约规则时拒绝打包
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_InvalidManifest_Rejected(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-invalid-manifest");
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), """
        {
          "id": "pack-invalid",
          "version": "1.0.0"
        }
        """, cancellationToken);
        File.Copy(RealEntryDllPath, Path.Combine(stage, EntryName), overwrite: true);

        var exception = (await Assert.That(async () => await new FurionPacker().PackAsync(new FurionPackOptions { SourceDirectory = stage, OutputPath = NewOutputPath() }, cancellationToken)).ThrowsExactly<FurionPackException>())!;

        await Assert.That(exception.Message).Contains("manifest is invalid").WithComparison(StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 验证入口目标框架与目录推导不一致时拒绝打包
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_EntryTargetFrameworkMismatch_Rejected(CancellationToken cancellationToken)
    {
        var stage = Path.Combine(_work, "net9.0");
        Directory.CreateDirectory(stage);
        File.Copy(typeof(FurionPackerEndToEndTests).Assembly.Location, Path.Combine(stage, "Pack.Mismatch.dll"), overwrite: true);
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), """
        {
          "id": "pack-mismatch",
          "name": "pack-mismatch",
          "version": "1.0.0",
          "entry": "Pack.Mismatch.dll"
        }
        """, cancellationToken);

        var exception = (await Assert.That(async () => await new FurionPacker().PackAsync(new FurionPackOptions { SourceDirectory = stage, OutputPath = NewOutputPath() }, cancellationToken)).ThrowsExactly<FurionPackException>())!;

        await Assert.That(exception.Message).Contains("target framework").WithComparison(StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 验证未随包携带运行时资产的依赖进入打包期提示
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_DeclaredPackageWithoutCarriedAssets_IsReportedAsWarning(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-uncarried");
        const string entryName = "Pack.Uncarried.dll";
        File.Copy(RealEntryDllPath, Path.Combine(stage, entryName), overwrite: true);
        await File.WriteAllTextAsync(Path.Combine(stage, "Pack.Uncarried.deps.json"), """
        {
          "libraries": {
            "Acme.Missing/1.0.0": { "type": "package" },
            "Pack.Uncarried/1.0.0": { "type": "project" }
          },
          "targets": {
            "net11.0": {
              "Acme.Missing/1.0.0": { "runtime": { "lib/net11.0/Acme.Missing.dll": {} } }
            }
          }
        }
        """, cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), """
        {
          "id": "pack-uncarried",
          "name": "pack-uncarried",
          "version": "1.0.0",
          "entry": "Pack.Uncarried.dll"
        }
        """, cancellationToken);

        var result = await new FurionPacker().PackAsync(new FurionPackOptions { SourceDirectory = stage, OutputPath = NewOutputPath() }, cancellationToken);

        await Assert.That(result.Warnings).IsNotNull();
        await Assert.That(result.Warnings!).Contains(warning => warning.Contains("Acme.Missing", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证元包与 RID 原生包不进入打包期提示
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_MetaPackageAndRidTargetAssets_AreNotReportedAsWarning(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-asset-kinds");
        const string entryName = "Pack.AssetKinds.dll";
        File.Copy(RealEntryDllPath, Path.Combine(stage, entryName), overwrite: true);
        await File.WriteAllTextAsync(Path.Combine(stage, "Pack.AssetKinds.deps.json"), """
        {
          "libraries": {
            "Acme.Meta/1.0.0": { "type": "package" },
            "Acme.Managed/1.0.0": { "type": "package" },
            "Acme.RidNative/1.0.0": { "type": "package" },
            "Pack.AssetKinds/1.0.0": { "type": "project" }
          },
          "targets": {
            "net11.0": {
              "Acme.Meta/1.0.0": { "dependencies": { "Acme.Managed": "1.0.0" } },
              "Acme.Managed/1.0.0": { "runtime": { "lib/net11.0/Acme.Managed.dll": {} } },
              "Acme.RidNative/1.0.0": { "runtimeTargets": { "runtimes/win-x64/native/ridnative.dll": { "rid": "win-x64", "assetType": "native" } } }
            }
          }
        }
        """, cancellationToken);
        File.WriteAllBytes(Path.Combine(stage, "Acme.Managed.dll"), [0x02]);
        Directory.CreateDirectory(Path.Combine(stage, "runtimes", "win-x64", "native"));
        File.WriteAllBytes(Path.Combine(stage, "runtimes", "win-x64", "native", "ridnative.dll"), [0x03]);
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), """
        {
          "id": "pack-asset-kinds",
          "name": "pack-asset-kinds",
          "version": "1.0.0",
          "entry": "Pack.AssetKinds.dll"
        }
        """, cancellationToken);
        var output = NewOutputPath();

        var result = await new FurionPacker().PackAsync(new FurionPackOptions { SourceDirectory = stage, OutputPath = output }, cancellationToken);

        await Assert.That(result.Warnings ?? []).DoesNotContain(static warning => warning.Contains("NuGet package", StringComparison.Ordinal));
        using var archive = ZipFile.OpenRead(output);
        using var reader = new StreamReader(archive.GetEntry("furion-plugin.json")!.Open());
        var manifest = JsonNode.Parse(await reader.ReadToEndAsync(cancellationToken))!.AsObject();
        var packages = manifest["nugetPackages"]!.AsObject();
        await Assert.That(packages["Acme.Managed"]!.GetValue<string>()).IsEqualTo("1.0.0");
        await Assert.That(packages["Acme.RidNative"]!.GetValue<string>()).IsEqualTo("1.0.0");
    }

    /// <summary>
    /// 验证 RID 目标资产未随包携带时仍进入打包期提示
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_RidTargetAssetWithoutCarriedFile_IsReportedAsWarning(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-uncarried-rid");
        const string entryName = "Pack.UncarriedRid.dll";
        File.Copy(RealEntryDllPath, Path.Combine(stage, entryName), overwrite: true);
        await File.WriteAllTextAsync(Path.Combine(stage, "Pack.UncarriedRid.deps.json"), """
        {
          "libraries": {
            "Acme.RidMissing/1.0.0": { "type": "package" },
            "Pack.UncarriedRid/1.0.0": { "type": "project" }
          },
          "targets": {
            "net11.0": {
              "Acme.RidMissing/1.0.0": { "runtimeTargets": { "runtimes/win-x64/native/missingnative.dll": { "rid": "win-x64", "assetType": "native" } } }
            }
          }
        }
        """, cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), """
        {
          "id": "pack-uncarried-rid",
          "name": "pack-uncarried-rid",
          "version": "1.0.0",
          "entry": "Pack.UncarriedRid.dll"
        }
        """, cancellationToken);

        var result = await new FurionPacker().PackAsync(new FurionPackOptions { SourceDirectory = stage, OutputPath = NewOutputPath() }, cancellationToken);

        await Assert.That(result.Warnings).IsNotNull();
        await Assert.That(result.Warnings!).Contains(warning => warning.Contains("Acme.RidMissing", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证清单声明的宿主提供程序集不随包携带
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_DeclaredHostAssemblies_AreExcludedWithArtifacts(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-host-assemblies");
        const string entryName = "Pack.HostAssemblies.dll";
        File.Copy(RealEntryDllPath, Path.Combine(stage, entryName), overwrite: true);
        File.WriteAllBytes(Path.Combine(stage, "Acme.Common.dll"), [0x01]);
        File.WriteAllBytes(Path.Combine(stage, "Acme.Common.pdb"), [0x02]);
        File.WriteAllText(Path.Combine(stage, "Acme.Common.xml"), "<doc />");
        Directory.CreateDirectory(Path.Combine(stage, "fr"));
        File.WriteAllBytes(Path.Combine(stage, "fr", "Acme.Common.resources.dll"), [0x03]);
        File.WriteAllBytes(Path.Combine(stage, "Acme.Keep.dll"), [0x04]);
        await File.WriteAllTextAsync(Path.Combine(stage, "Pack.HostAssemblies.deps.json"), """
        {
          "libraries": {
            "Acme.Common/2.0.0": { "type": "package" },
            "Acme.Keep/1.0.0": { "type": "package" },
            "Pack.HostAssemblies/1.0.0": { "type": "project" }
          },
          "targets": {
            "net11.0": {
              "Acme.Common/2.0.0": { "runtime": { "lib/net11.0/Acme.Common.dll": {} } },
              "Acme.Keep/1.0.0": { "runtime": { "lib/net11.0/Acme.Keep.dll": {} } }
            }
          }
        }
        """, cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), """
        {
          "id": "pack-host-assemblies",
          "name": "pack-host-assemblies",
          "version": "1.0.0",
          "entry": "Pack.HostAssemblies.dll",
          "hostAssemblies": ["Acme.Common.dll"]
        }
        """, cancellationToken);
        var output = NewOutputPath();

        var result = await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = output,
            IncludeXmlDocs = true
        }, cancellationToken);

        using (var archive = ZipFile.OpenRead(output))
        {
            var names = archive.Entries.Select(static entry => entry.FullName).ToHashSet(StringComparer.Ordinal);
            await Assert.That(names).DoesNotContain("Acme.Common.dll");
            await Assert.That(names).DoesNotContain("Acme.Common.pdb");
            await Assert.That(names).DoesNotContain("Acme.Common.xml");
            await Assert.That(names).DoesNotContain("fr/Acme.Common.resources.dll");
            await Assert.That(names).Contains("Acme.Keep.dll");
            using var reader = new StreamReader(archive.GetEntry("furion-plugin.json")!.Open());
            var manifest = JsonNode.Parse(await reader.ReadToEndAsync(cancellationToken))!.AsObject();
            var packages = manifest["nugetPackages"]!.AsObject();
            await Assert.That(packages["Acme.Keep"]!.GetValue<string>()).IsEqualTo("1.0.0");
            await Assert.That(packages.ContainsKey("Acme.Common")).IsFalse();
            await Assert.That(manifest["hostAssemblies"]!.AsArray().Select(static node => node!.GetValue<string>()))
                .IsEquivalentTo(["Acme.Common.dll"], CollectionOrdering.Matching);
        }

        await Assert.That(result.ExcludedProvidedAssemblies ?? []).Contains("Acme.Common");
        await Assert.That(result.Warnings ?? []).DoesNotContain(static warning => warning.Contains("Acme.Common", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证声明但未暂存的宿主提供程序集给出提示
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_DeclaredHostAssemblyNotStaged_Warns(CancellationToken cancellationToken)
    {
        var stage = NewDirectory("stage-host-assembly-missing");
        const string entryName = "Pack.HostAssemblyMissing.dll";
        File.Copy(RealEntryDllPath, Path.Combine(stage, entryName), overwrite: true);
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), """
        {
          "id": "pack-host-missing",
          "name": "pack-host-missing",
          "version": "1.0.0",
          "entry": "Pack.HostAssemblyMissing.dll",
          "hostAssemblies": ["Acme.Absent"]
        }
        """, cancellationToken);

        var result = await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = NewOutputPath()
        }, cancellationToken);

        await Assert.That(result.Warnings).IsNotNull();
        await Assert.That(result.Warnings!).Contains(warning => warning.Contains("Acme.Absent", StringComparison.Ordinal));
    }

    /// <summary>
    /// 在工作目录下新建子目录
    /// </summary>
    /// <param name="name">子目录名前缀</param>
    /// <returns>新目录绝对路径</returns>
    private string NewDirectory(string name)
    {
        var path = Path.Combine(_work, name + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>
    /// 生成唯一的输出包路径
    /// </summary>
    /// <returns>.fpkg 文件绝对路径</returns>
    private string NewOutputPath() => Path.Combine(_work, "out-" + Guid.NewGuid().ToString("N") + ".fpkg");
}
