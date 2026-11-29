// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace Furion.Pack;

/// <summary>
/// 插件包签名与验签分部
/// </summary>
internal sealed partial class FurionPacker
{
    /// <summary>
    /// 读取可复现构建时间
    /// </summary>
    /// <remarks>
    /// <c>SOURCE_DATE_EPOCH</c> 的值为 Unix 秒。
    /// 只接受非负整数秒，其余取值返回空。
    /// </remarks>
    /// <returns>固定签名时间，未设置时为空</returns>
    private static DateTimeOffset? ResolveSourceDateEpoch()
    {
        var raw = Environment.GetEnvironmentVariable("SOURCE_DATE_EPOCH");
        return long.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds >= 0
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;
    }

    /// <summary>
    /// 生成包内清单，提供私钥时签名
    /// </summary>
    /// <param name="root">清单根对象</param>
    /// <param name="options">打包选项</param>
    /// <param name="entry">入口程序集相对路径</param>
    /// <param name="sourceFull">源目录绝对路径</param>
    /// <param name="files">包内条目名到源文件绝对路径的映射，不含清单</param>
    /// <param name="physicalEntries">入口程序集在包内的全部物理相对路径</param>
    /// <param name="signer">签名器</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>包内清单文本、是否签名、作者公钥指纹</returns>
    /// <exception cref="FurionPackException">私钥、署名或入口程序集不满足签名要求时抛出</exception>
    /// <exception cref="IOException">读取源文件失败时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">没有读取源文件的权限时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌被触发时抛出</exception>
    private static async Task<(string Manifest, bool Signed, string? Fingerprint)> BuildPackagedManifestAsync(
        JsonObject root,
        FurionPackOptions options,
        string? entry,
        string sourceFull,
        IReadOnlyDictionary<string, string> files,
        IReadOnlyList<string> physicalEntries,
        FurionPackageSigner signer,
        CancellationToken cancellationToken)
    {
        var key = ResolvePrivateKey(options, out var ownsKey);
        if (key is null)
        {
            RemoveProperty(root, "signature");
            root.Remove("packageSha256");
            return (root.ToJsonString(), false, null);
        }

        try
        {
            if (string.IsNullOrWhiteSpace(options.Signer))
            {
                throw new FurionPackException(
                    "An author private key was provided without a signer display name. " +
                    "Fix: pass --signer \"Name <mail@example.com>\" together with --key-file.",
                    FurionPackCodes.SigningKeyMissing);
            }

            RemoveProperty(root, "signature");
            var packageFiles = files.Select(pair =>
                new KeyValuePair<string, Func<CancellationToken, Task<Stream>>>(pair.Key,
                    _ => Task.FromResult<Stream>(File.OpenRead(pair.Value)))).ToArray();
            root["packageSha256"] = await FurionPackageEntryDigest.ComputePackageAsync(packageFiles, cancellationToken).ConfigureAwait(false);

            var writeOptions = new JsonSerializerOptions { WriteIndented = true };
            var unsignedManifest = root.ToJsonString(writeOptions);

            string? entrySha256Hex = null;
            if (!string.IsNullOrWhiteSpace(entry) && physicalEntries.Count > 0)
            {
                var entryFiles = physicalEntries.Select(path =>
                    new KeyValuePair<string, Func<CancellationToken, Task<Stream>>>(path,
                        token =>
                        {
                            var fullPath = Path.GetFullPath(Path.Combine(sourceFull, path.Replace('/', Path.DirectorySeparatorChar)));
                            if (!FurionPluginPaths.IsWithin(sourceFull, fullPath) || !File.Exists(fullPath))
                            {
                                throw new FurionPackException($"Entry assembly '{path}' declared in manifest was not found in source directory.", FurionPackCodes.PackageInvalidManifest);
                            }

                            return Task.FromResult<Stream>(File.OpenRead(fullPath));
                        })).ToArray();
                entrySha256Hex = await FurionPackageEntryDigest.ComputeAsync(entryFiles, cancellationToken).ConfigureAwait(false);
            }

            var signedAtUtc = options.SignedAtUtc ?? ResolveSourceDateEpoch() ?? DateTimeOffset.UtcNow;
            var signature = signer.Sign(unsignedManifest, entrySha256Hex, key, options.Signer!, signedAtUtc, options.SignatureVersion);
            var signatureNode = JsonSerializer.SerializeToNode(signature, new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase
            });

            root["signature"] = signatureNode;
            return (root.ToJsonString(writeOptions), true, signature.Fingerprint);
        }
        finally
        {
            if (ownsKey)
            {
                key.Dispose();
            }
        }
    }

    /// <summary>
    /// 解析作者私钥
    /// </summary>
    /// <param name="options">打包选项</param>
    /// <param name="ownsKey">返回值是否为方法内新建、应由调用方释放</param>
    /// <returns>作者私钥，未提供签名材料时为空</returns>
    /// <exception cref="FurionPackException">私钥文件缺失、PEM 非法或位数不足时抛出</exception>
    private static RSA? ResolvePrivateKey(FurionPackOptions options, out bool ownsKey)
    {
        if (options.AuthorPrivateKey is not null)
        {
            ownsKey = false;
            return EnsureStrongKey(options.AuthorPrivateKey, disposeOnFailure: false);
        }

        if (!string.IsNullOrWhiteSpace(options.AuthorPrivateKeyPem))
        {
            var pemKey = RSA.Create();
            try
            {
                pemKey.ImportFromPem(options.AuthorPrivateKeyPem);
                EnsureStrongKey(pemKey, disposeOnFailure: true);
            }
            catch (Exception exception) when (exception is CryptographicException or ArgumentException or FormatException)
            {
                pemKey.Dispose();
                throw new FurionPackException("Author private key PEM is invalid or is not an RSA private key.", exception, FurionPackCodes.SigningKeyInvalid);
            }

            ownsKey = true;
            return pemKey;
        }

        if (string.IsNullOrWhiteSpace(options.AuthorKeyPath))
        {
            ownsKey = false;
            return null;
        }

        if (!File.Exists(options.AuthorKeyPath))
        {
            throw new FurionPackException($"Author private key file '{options.AuthorKeyPath}' was not found.", FurionPackCodes.SigningKeyNotFound);
        }

        var key = RSA.Create();
        try
        {
            key.ImportFromPem(File.ReadAllText(options.AuthorKeyPath));
            EnsureStrongKey(key, disposeOnFailure: true);
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException or FormatException)
        {
            key.Dispose();
            throw new FurionPackException("Author private key PEM is invalid or is not an RSA private key.", exception, FurionPackCodes.SigningKeyInvalid);
        }

        ownsKey = true;
        return key;
    }

    /// <summary>
    /// 要求作者私钥满足最小强度
    /// </summary>
    /// <remarks>
    /// RSA 私钥至少 2048 位。
    /// </remarks>
    /// <param name="key">作者私钥</param>
    /// <param name="disposeOnFailure">失败时是否释放私钥</param>
    /// <returns>原私钥</returns>
    /// <exception cref="FurionPackException">私钥位数低于 2048 时抛出</exception>
    private static RSA EnsureStrongKey(RSA key, bool disposeOnFailure)
    {
        var keySize = key.KeySize;
        if (keySize >= 2048)
        {
            return key;
        }

        if (disposeOnFailure)
        {
            key.Dispose();
        }

        throw new FurionPackException(
            $"Author private key is {keySize}-bit; at least 2048 bits are required for package signing.",
            FurionPackCodes.SigningKeyInvalid);
    }

    /// <summary>
    /// 向归档写入 UTF-8 无 BOM 文本条目
    /// </summary>
    /// <param name="archive">ZIP 归档</param>
    /// <param name="entryName">条目名</param>
    /// <param name="text">文本内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task WriteTextEntryAsync(ZipArchive archive, string entryName, string text, CancellationToken cancellationToken)
    {
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        entry.LastWriteTime = s_fixedEntryTimestamp;
        await using var stream = await entry.OpenAsync(cancellationToken);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        await writer.WriteAsync(text.AsMemory(), cancellationToken).ConfigureAwait(false);
    }
}
