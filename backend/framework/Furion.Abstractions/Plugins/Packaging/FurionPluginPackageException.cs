// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Packaging;

/// <summary>
/// 插件包异常
/// </summary>
/// <remarks>
/// 插件包解析或校验失败时抛出。
/// 只能由静态方法创建。
/// </remarks>
public sealed class FurionPluginPackageException : FurionException
{
    /// <summary>
    /// 清单校验失败错误码
    /// </summary>
    public const string InvalidManifestCode = "plugin.package.invalid_manifest";

    /// <summary>
    /// 缺少清单文件错误码
    /// </summary>
    public const string ManifestNotFoundCode = "plugin.package.manifest_not_found";

    /// <summary>
    /// 包本身非法错误码
    /// </summary>
    public const string InvalidPackageCode = "plugin.package.invalid";

    /// <summary>
    /// 作者签名校验失败错误码
    /// </summary>
    public const string InvalidSignatureCode = "plugin.package.signature_invalid";

    /// <summary>
    /// 初始化插件包异常
    /// </summary>
    /// <param name="code">稳定错误码</param>
    /// <param name="message">错误描述</param>
    /// <param name="details">校验错误明细，没有时传空</param>
    private FurionPluginPackageException(string code, string message, IReadOnlyList<string>? details) : base(code, message, null, null, details ?? [])
    {
    }

    /// <summary>
    /// 创建清单校验失败异常
    /// </summary>
    /// <param name="details">全部校验错误明细</param>
    /// <returns>清单校验失败的插件包异常</returns>
    /// <exception cref="ArgumentNullException">明细为空时抛出</exception>
    public static FurionPluginPackageException InvalidManifest(IReadOnlyList<string> details)
    {
        ArgumentNullException.ThrowIfNull(details);
        return new(InvalidManifestCode, "Plugin manifest validation failed.", details);
    }

    /// <summary>
    /// 创建缺少清单文件异常
    /// </summary>
    /// <returns>缺少清单文件的插件包异常</returns>
    public static FurionPluginPackageException ManifestNotFound() => new(ManifestNotFoundCode, $"The package does not contain {FurionDefaults.ManifestFileName} at its root.", null);

    /// <summary>
    /// 创建包本身非法异常
    /// </summary>
    /// <param name="message">原因描述</param>
    /// <returns>包本身非法的插件包异常</returns>
    public static FurionPluginPackageException InvalidPackage(string message) => new(InvalidPackageCode, message, null);

    /// <summary>
    /// 创建作者签名校验失败异常
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="reason">失败原因</param>
    /// <returns>作者签名校验失败的插件包异常</returns>
    public static FurionPluginPackageException SignatureInvalid(string pluginId, string reason) => new(InvalidSignatureCode, $"Plugin '{pluginId}' author signature verification failed: {reason}", null);
}
