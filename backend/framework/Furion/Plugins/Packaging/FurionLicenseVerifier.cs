// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using System.Globalization;
using System.Security.Cryptography;

namespace Furion.Plugins.Packaging;

/// <summary>
/// 校验付费插件商业许可
/// </summary>
/// <remarks>
/// 许可由官方市场签发，绑定宿主指纹、插件标识和版本。
/// 许可有有效期时过期即失效，不填过期时间表示永久。
/// 宿主没配信任根或签名校验不通过一律拒绝。
/// </remarks>
/// <param name="timeProvider">时钟，为空时用系统时钟，默认空</param>
internal sealed class FurionLicenseVerifier(TimeProvider? timeProvider = null)
{
    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    /// <summary>
    /// 计算宿主指纹
    /// </summary>
    /// <remarks>
    /// 机器名、系统版本或应用目录变化后失配。
    /// </remarks>
    /// <returns>宿主指纹，SHA-256 十六进制</returns>
    public string ComputeHostFingerprint() => Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(Environment.MachineName + "|" + Environment.OSVersion.VersionString + "|" +
                               AppContext.BaseDirectory)));

    /// <summary>
    /// 校验付费插件许可
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">插件版本</param>
    /// <param name="licenseDocument">许可信封 JSON</param>
    /// <param name="publicKeyPem">官方市场公钥 PEM，空表示宿主未配置信任根</param>
    /// <exception cref="ArgumentNullException">插件标识、版本为空，或许可文档为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或版本为空或只含空白时抛出</exception>
    /// <exception cref="FurionPluginOperationException">许可校验不通过时抛出</exception>
    public void Verify(string pluginId, string version, string licenseDocument, string? publicKeyPem)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentNullException.ThrowIfNull(licenseDocument);
        if (string.IsNullOrWhiteSpace(publicKeyPem))
        {
            throw FurionPluginOperationException.LicenseInvalid(pluginId,
                "no license trust root is configured on this host.");
        }

        FurionLicenseEnvelope envelope;
        try
        {
            envelope = FurionJsonSerializer.Deserialize<FurionLicenseEnvelope>(licenseDocument, s_readOptions) ??
                       throw new JsonException("The license document is empty.");
        }
        catch (Exception ex) when (ex is FurionSerializationException or JsonException)
        {
            throw FurionPluginOperationException.LicenseInvalid(pluginId, "the license document is malformed.");
        }

        if (!string.Equals(envelope.PluginId, pluginId, StringComparison.Ordinal))
        {
            throw FurionPluginOperationException.LicenseInvalid(pluginId, "the license is bound to another plugin.");
        }

        if (!string.Equals(envelope.Version, version, StringComparison.Ordinal))
        {
            throw FurionPluginOperationException.LicenseInvalid(pluginId,
                "the license version does not match the installed version.");
        }

        if (!string.Equals(envelope.HostFingerprint, ComputeHostFingerprint(), StringComparison.Ordinal))
        {
            throw FurionPluginOperationException.LicenseInvalid(pluginId, "the license is bound to another host.");
        }

        if (!string.IsNullOrEmpty(envelope.ExpiresAtUtc))
        {
            if (!DateTimeOffset.TryParse(envelope.ExpiresAtUtc, CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind, out var expires))
            {
                throw FurionPluginOperationException.LicenseInvalid(pluginId, "the license expiry is malformed.");
            }

            if (expires <= _timeProvider.GetUtcNow())
            {
                throw FurionPluginOperationException.LicenseInvalid(pluginId, "the license has expired.");
            }
        }

        var payload = BuildCanonicalPayload(envelope);
        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(publicKeyPem);
            if (!rsa.VerifyData(Encoding.UTF8.GetBytes(payload), Convert.FromBase64String(envelope.Signature),
                    HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
            {
                throw FurionPluginOperationException.LicenseInvalid(pluginId, "signature verification failed.");
            }
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
        {
            throw FurionPluginOperationException.LicenseInvalid(pluginId,
                "the license signature or trust root is invalid.");
        }
    }

    /// <summary>
    /// 计算许可文件路径
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>许可文件绝对路径</returns>
    /// <exception cref="ArgumentException">插件标识非法或解析到许可目录之外时抛出</exception>
    public static string GetLicensePath(FurionOptions options, IHostEnvironment environment, string pluginId)
    {
        if (!FurionPluginIds.IsValid(pluginId))
        {
            throw new ArgumentException($"Plugin id '{pluginId}' is not a valid plugin identifier.", nameof(pluginId));
        }

        var root = Path.Combine(environment.ContentRootPath, options.PluginHost.DataDirectory, "licenses");
        var path = Path.Combine(root, pluginId + ".furion");
        return !FurionPluginPaths.IsWithin(root, path)
            ? throw new ArgumentException($"Plugin id '{pluginId}' resolves outside the license directory.",
                nameof(pluginId))
            : path;
    }

    /// <summary>
    /// 删除插件许可文件
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="pluginId">插件标识</param>
    public static void Remove(FurionOptions options, IHostEnvironment environment, string pluginId)
    {
        var path = GetLicensePath(options, environment, pluginId);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// 构建签名规范化载荷
    /// </summary>
    /// <param name="envelope">许可信封</param>
    /// <returns>规范化载荷</returns>
    private static string BuildCanonicalPayload(FurionLicenseEnvelope envelope) => envelope.PluginId + "\n" +
                                                                                   envelope.Version + "\n" + envelope.HostFingerprint + "\n" + envelope.IssuedAtUtc + "\n" + envelope.ExpiresAtUtc;

    /// <summary>
    /// 许可读取选项
    /// </summary>
    private static readonly JsonSerializerOptions s_readOptions =
        new(JsonSerializerOptions.Default) { PropertyNameCaseInsensitive = true };

    /// <summary>
    /// 许可信封
    /// </summary>
    /// <remarks>
    /// 任一字段改动都会让签名失效。
    /// </remarks>
    /// <param name="PluginId">插件标识</param>
    /// <param name="Version">绑定版本</param>
    /// <param name="HostFingerprint">宿主指纹</param>
    /// <param name="IssuedAtUtc">签发时间，ISO 8601 格式</param>
    /// <param name="ExpiresAtUtc">过期时间，ISO 8601 格式，空表示永久</param>
    /// <param name="Signature">RSA-SHA256 PKCS1 签名，Base64 编码</param>
    internal sealed record FurionLicenseEnvelope(
        string PluginId,
        string Version,
        string HostFingerprint,
        string IssuedAtUtc,
        string? ExpiresAtUtc,
        string Signature);
}
