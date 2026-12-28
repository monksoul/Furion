// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using System.IO.Compression;
using System.Security.Cryptography;

namespace Furion.Pack;

/// <summary>
/// 插件包打包引擎
/// </summary>
/// <remarks>
/// 把暂存目录打成 .fpkg 插件包。
/// 大脑、平台契约与清单声明的宿主提供程序集不随包携带。
/// 提供作者私钥时包内写入 RSA-SHA256 签名。
/// </remarks>
internal sealed partial class FurionPacker
{
    /// <summary>
    /// 包内条目的固定时间戳
    /// </summary>
    /// <remarks>
    /// 所有条目写入同一个固定时间，签名时间固定时两次打包字节一致。
    /// 该时间只属于包内元数据，安装后的文件修改时间由宿主设置。
    /// </remarks>
    private static readonly DateTimeOffset s_fixedEntryTimestamp = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// 依赖清单里的运行时资产节名
    /// </summary>
    private static readonly string[] s_runtimeAssetSections = ["runtime", "native", "runtimeTargets"];

    /// <summary>
    /// 插件包签名器
    /// </summary>
    private readonly FurionPackageSigner _signer = new();

    /// <summary>
    /// 执行打包
    /// </summary>
    /// <remarks>
    /// 写入失败不留下半个产物，并发写同一输出时以最后一次为准。
    /// </remarks>
    /// <param name="options">打包选项</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>打包结果</returns>
    /// <exception cref="ArgumentNullException">打包选项为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">签名方案版本不是当前版本时抛出</exception>
    /// <exception cref="CryptographicException">私钥不能对清单签名时抛出</exception>
    /// <exception cref="FurionPackException">打包输入、输出或签名材料不合法时抛出</exception>
    /// <exception cref="IOException">读写源文件或输出文件失败时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">没有读取源目录或写入输出目录的权限时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌被触发时抛出</exception>
    public async Task<FurionPackResult> PackAsync(FurionPackOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        var source = RequireDirectory(options.SourceDirectory, "Source directory", FurionPackCodes.IoSourceNotFound);
        var sourceFiles = EnumerateSourceFiles(source, cancellationToken);
        var projectFile = sourceFiles
            .FirstOrDefault(static path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".sln", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase));
        if (projectFile is not null)
        {
            throw new FurionPackException(
                $"Source directory '{source}' looks like a project root because it contains '{Path.GetRelativePath(source, projectFile)}'. " +
                "Fix: point --source at the build output that contains the entry assembly and its dependencies, for example bin/Release/net11.0 or bin/Release/net11.0/publish.",
                FurionPackCodes.PackageSourceNotStaging);
        }

        var signingSources = (options.AuthorPrivateKey is not null ? 1 : 0)
            + (string.IsNullOrWhiteSpace(options.AuthorPrivateKeyPem) ? 0 : 1)
            + (string.IsNullOrWhiteSpace(options.AuthorKeyPath) ? 0 : 1);
        switch (signingSources)
        {
            case > 1:
                throw new FurionPackException(
                    "More than one author signing key source was provided. " +
                    "Fix: set exactly one of AuthorPrivateKey, AuthorPrivateKeyPem or AuthorKeyPath.",
                    FurionPackCodes.SigningKeyConflict);
            case 0 when !string.IsNullOrWhiteSpace(options.Signer):
                throw new FurionPackException(
                    "A signer name was provided without author signing key material. " +
                    "Fix: pass a signing key together with the signer name, or remove the signer name to produce an unsigned package.",
                    FurionPackCodes.SigningKeyMissing);
        }

        var manifestPath = Path.Combine(source, FurionDefaults.ManifestFileName);
        if (!File.Exists(manifestPath))
        {
            throw new FurionPackException($"Manifest '{FurionDefaults.ManifestFileName}' was not found at the root of source directory '{source}'.", FurionPackCodes.PackageManifestNotFound);
        }

        var manifestText = await File.ReadAllTextAsync(manifestPath, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        var root = ParseManifestRoot(manifestText);

        var pluginId = ReadString(root, "id");
        if (string.IsNullOrWhiteSpace(pluginId))
        {
            throw new FurionPackException("Manifest field 'id' is required.", FurionPackCodes.PackageInvalidManifest);
        }

        var version = ReadString(root, "version");
        var entry = ReadString(root, "entry");

        var manifest = ValidateManifest(manifestText);
        var ownedContracts = ReadStringArray(root, "sharedContracts");

        var sourceFull = Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var outputFull = Path.GetFullPath(options.OutputPath);
        EnsureOutputKeepsSource(manifestPath, outputFull);

        var files = CollectFiles(sourceFiles, sourceFull, outputFull, options, manifest.Shape is FurionPluginShape.Process,
            manifest.HostAssemblies, out var excludedProvided, out var unmatchedHostAssemblies, out var excludedXml, cancellationToken);
        EnsureEntryFilePresent(entry, files);
        EnsureEndpointFilesPresent(manifest, files);
        EnsureIconFilePresent(manifest, files);
        EnsureFrontendEntryPresent(manifest, files);
        EnsureProcessCommandPresent(manifest, files);
        ValidateSharedContracts(files, ownedContracts);
        var warnings = new List<string>();
        foreach (var name in unmatchedHostAssemblies)
        {
            warnings.Add($"Manifest declares host assembly '{name}' but no matching file was staged; nothing was excluded for it.");
        }

        if (excludedXml > 0)
        {
            warnings.Add($"{excludedXml} XML documentation file(s) were excluded because IncludeXmlDocs is false. Set IncludeXmlDocs to true if the package should carry XML documentation.");
        }

        var physicalEntries = ApplyGeneratedFields(root, sourceFull, entry, files, manifest.HostAssemblies, warnings);

        var derivedFrameworks = ReadDerivedTargetFrameworks(root);
        ValidateEntryAssembly(sourceFull, entry, files, manifest, derivedFrameworks);
        warnings.AddRange(FurionRuntimeRiskInspector.Inspect(files, manifest.Shape, cancellationToken));

        var (packagedManifest, signed, fingerprint) = await BuildPackagedManifestAsync(
            root, options, entry, sourceFull, files, physicalEntries, _signer, cancellationToken).ConfigureAwait(false);
        EnsureSignedOutputNotDowngraded(outputFull, signed, fingerprint, options);

        var outputDirectory = Path.GetDirectoryName(outputFull);
        if (!string.IsNullOrEmpty(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        var tempPath = outputFull + "." + Path.GetRandomFileName() + ".tmp";
        try
        {
            await using (var fileStream = File.Create(tempPath))
            await using (var archive = new ZipArchive(fileStream, ZipArchiveMode.Create))
            {
                await WriteTextEntryAsync(archive, FurionDefaults.ManifestFileName, packagedManifest, cancellationToken).ConfigureAwait(false);
                foreach (var (entryName, fullPath) in files)
                {
                    await using var input = File.OpenRead(fullPath);
                    var zipEntry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
                    zipEntry.LastWriteTime = s_fixedEntryTimestamp;
                    await using var output = await zipEntry.OpenAsync(cancellationToken);
                    await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
                }
            }

            File.Move(tempPath, outputFull, overwrite: true);
        }
        catch
        {
            TryDeleteTempFile(tempPath);
            throw;
        }

        return new FurionPackResult(outputFull, pluginId, version, entry, files.Count + 1, signed, fingerprint, excludedProvided, warnings.Count > 0 ? warnings : null);
    }
}
