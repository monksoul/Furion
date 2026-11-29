// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Plugins.Registry;

/// <summary>
/// 待重启升级副本的信任判定
/// </summary>
/// <remarks>
/// 安装期与重启应用期使用同一条件，结果取决于当时受信配置。
/// 只看当前受信作者与受信指纹库，未签名一律不受信。
/// 只返回状态，是否拒绝由调用方按信任策略决定。
/// </remarks>
internal static class FurionStagedUpgradeTrust
{
    /// <summary>
    /// 解析副本清单在当前配置下的信任状态
    /// </summary>
    /// <param name="manifest">副本清单</param>
    /// <param name="options">大脑配置</param>
    /// <param name="trustStore">受信作者指纹库，可为空</param>
    /// <returns>信任状态</returns>
    /// <exception cref="ArgumentNullException">清单或配置为空时抛出</exception>
    public static FurionPackageTrustStatus Resolve(FurionPluginManifest manifest, FurionOptions options, IFurionPackageTrustStore? trustStore)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(options);
        if (manifest.Signature is not { } signature)
        {
            return FurionPackageTrustStatus.Untrusted;
        }

        var trustedAuthors = options.PluginHost.TrustedAuthors ?? [];
        if (trustedAuthors.Any(fingerprint => string.Equals(fingerprint, signature.Fingerprint, StringComparison.OrdinalIgnoreCase)))
        {
            return FurionPackageTrustStatus.Trusted;
        }

        return trustStore?.Contains(signature.Fingerprint) == true
            ? FurionPackageTrustStatus.Trusted
            : FurionPackageTrustStatus.Untrusted;
    }
}
