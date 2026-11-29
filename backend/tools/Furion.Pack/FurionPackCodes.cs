// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Pack;

/// <summary>
/// 打包工具的稳定错误码
/// </summary>
/// <remarks>
/// 码值发布后不再更改。
/// </remarks>
internal static class FurionPackCodes
{
    /// <summary>
    /// 源目录不存在
    /// </summary>
    public const string IoSourceNotFound = "plugin.io.source_not_found";

    /// <summary>
    /// 打包源不是暂存目录
    /// </summary>
    public const string PackageSourceNotStaging = "plugin.package.source_not_staging";

    /// <summary>
    /// 产物会覆盖源目录或已有文件
    /// </summary>
    public const string IoOutputOverwritesSource = "plugin.io.output_overwrites_source";

    /// <summary>
    /// 输出路径或源目录拒绝访问
    /// </summary>
    public const string IoAccessDenied = "plugin.io.access_denied";

    /// <summary>
    /// 共享契约缺失
    /// </summary>
    public const string PackageSharedContractMissing = "plugin.package.shared_contract_missing";

    /// <summary>
    /// 入口缺少契约
    /// </summary>
    public const string PackageEntryMissingContract = "plugin.package.entry_missing_contract";

    /// <summary>
    /// 入口不是插件
    /// </summary>
    public const string PackageEntryNotPlugin = "plugin.package.entry_not_plugin";

    /// <summary>
    /// 入口构造函数不合法
    /// </summary>
    public const string PackageEntryConstructorInvalid = "plugin.package.entry_constructor_invalid";

    /// <summary>
    /// 清单声明的端点静态文件不在包内
    /// </summary>
    public const string PackageEndpointFileMissing = "plugin.package.endpoint_file_missing";

    /// <summary>
    /// 签名参数冲突
    /// </summary>
    public const string SigningKeyConflict = "plugin.signing_key_conflict";

    /// <summary>
    /// 缺少签名私钥
    /// </summary>
    public const string SigningKeyMissing = "plugin.signing_key_missing";

    /// <summary>
    /// 签名私钥不可用
    /// </summary>
    public const string SigningKeyInvalid = "plugin.signing_key_invalid";

    /// <summary>
    /// 签名私钥文件不存在
    /// </summary>
    public const string SigningKeyNotFound = "plugin.signing_key_not_found";

    /// <summary>
    /// 签名私钥错误码前缀
    /// </summary>
    public const string SigningKeyPrefix = "plugin.signing_key";

    /// <summary>
    /// 打包错误码前缀
    /// </summary>
    public const string PackagePrefix = "plugin.package";

    /// <summary>
    /// 输入输出错误码前缀
    /// </summary>
    public const string IoPrefix = "plugin.io";

    /// <summary>
    /// 目标框架错误码前缀
    /// </summary>
    public const string TargetFrameworkPrefix = "plugin.target_framework";

    /// <summary>
    /// 包本身非法，与大脑同码
    /// </summary>
    public const string PackageInvalid = FurionPluginPackageException.InvalidPackageCode;

    /// <summary>
    /// 清单校验失败，与大脑同码
    /// </summary>
    public const string PackageInvalidManifest = FurionPluginPackageException.InvalidManifestCode;

    /// <summary>
    /// 缺少清单文件，与大脑同码
    /// </summary>
    public const string PackageManifestNotFound = FurionPluginPackageException.ManifestNotFoundCode;

    /// <summary>
    /// 目标框架不兼容，与大脑同码
    /// </summary>
    public const string TargetFrameworkIncompatible = FurionPluginVersionException.RuntimeIncompatibleCode;
}
