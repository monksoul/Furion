// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;

namespace Furion.Web.Frontend;

/// <summary>
/// 前端静态资源外发策略
/// </summary>
/// <remarks>
/// 插件槽、管理槽与根槽共用同一份拒绝名单。
/// 构建残留与部署配置在任何槽位都不外发。
/// 预压缩副本按去掉压缩后缀后的逻辑资源名判定。
/// </remarks>
internal static class FurionFrontendAssetPolicy
{
    /// <summary>
    /// 前端目录里一律不外发的文件后缀
    /// </summary>
    private static readonly FrozenSet<string> s_deniedAssetExtensions = new[]
    {
        ".map", ".pdb", ".xml", ".config", ".log", ".csproj", ".user", ".env", ".db", ".sqlite", ".nupkg", ".snupkg",
        ".pem", ".key", ".pfx", ".p12"
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 拒绝外发后缀集合的字符跨度查找视图
    /// </summary>
    private static readonly FrozenSet<string>.AlternateLookup<ReadOnlySpan<char>> s_deniedAssetExtensionsLookup =
        s_deniedAssetExtensions.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>
    /// 去掉预压缩后缀，取回逻辑资源路径
    /// </summary>
    /// <remarks>
    /// 只去掉 .br 与 .gz 后缀。
    /// </remarks>
    /// <param name="assetPath">请求命中的资源路径</param>
    /// <returns>逻辑资源路径</returns>
    public static string StripPrecompressedSuffix(string assetPath) =>
        assetPath.EndsWith(".br", StringComparison.OrdinalIgnoreCase) || assetPath.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
            ? assetPath[..^3]
            : assetPath;

    /// <summary>
    /// 去掉预压缩后缀，取回逻辑资源路径
    /// </summary>
    /// <param name="assetPath">请求命中的资源路径</param>
    /// <returns>逻辑资源路径</returns>
    public static ReadOnlySpan<char> StripPrecompressedSuffix(ReadOnlySpan<char> assetPath) =>
        assetPath.EndsWith(".br", StringComparison.OrdinalIgnoreCase) || assetPath.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
            ? assetPath[..^3]
            : assetPath;

    /// <summary>
    /// 判断资源是否属于拒绝外发的文件
    /// </summary>
    /// <remarks>
    /// 以 .env 或 appsettings 开头、以 .deps.json 结尾的文件名同样拒绝。
    /// 以点开头的文件与密钥、证书文件一律拒绝。
    /// </remarks>
    /// <param name="assetPath">逻辑资源路径</param>
    /// <returns>不外发时返回真</returns>
    public static bool IsDeniedAsset(string assetPath) => IsDeniedAsset(assetPath.AsSpan());

    /// <summary>
    /// 判断资源是否属于拒绝外发的文件
    /// </summary>
    /// <param name="assetPath">逻辑资源路径</param>
    /// <returns>不外发时返回真</returns>
    public static bool IsDeniedAsset(ReadOnlySpan<char> assetPath)
    {
        var fileName = Path.GetFileName(assetPath);
        if (fileName.StartsWith(".env", StringComparison.OrdinalIgnoreCase)
            || fileName.StartsWith("appsettings", StringComparison.OrdinalIgnoreCase)
            || fileName.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase)
            || (!fileName.IsEmpty && fileName[0] == '.'))
        {
            return true;
        }

        var extension = Path.GetExtension(fileName);
        return !extension.IsEmpty && s_deniedAssetExtensionsLookup.Contains(extension);
    }

    /// <summary>
    /// 按请求形态的相对路径判定是否不外发
    /// </summary>
    /// <param name="relativePath">相对路径，可带前导斜杠</param>
    /// <returns>不外发时返回真</returns>
    public static bool IsDeniedAssetPath(string relativePath) => IsDeniedAssetPath(relativePath.AsSpan());

    /// <summary>
    /// 按请求形态的相对路径判定是否不外发
    /// </summary>
    /// <param name="relativePath">相对路径，可带前导斜杠</param>
    /// <returns>不外发时返回真</returns>
    public static bool IsDeniedAssetPath(ReadOnlySpan<char> relativePath) =>
        IsDeniedAsset(StripPrecompressedSuffix(relativePath.TrimStart('/')));

    /// <summary>
    /// 判断资源路径是否可对外提供
    /// </summary>
    /// <param name="relativePath">相对路径</param>
    /// <returns>路径安全且不在拒绝外发名单时为真</returns>
    public static bool IsServableAssetPath(string relativePath) => IsServableAssetPath(relativePath.AsSpan());

    /// <summary>
    /// 判断资源路径是否可对外提供
    /// </summary>
    /// <param name="relativePath">相对路径</param>
    /// <returns>路径安全且不在拒绝外发名单时为真</returns>
    public static bool IsServableAssetPath(ReadOnlySpan<char> relativePath) =>
        FurionPluginPaths.IsSafeAssetPath(relativePath) && !IsDeniedAssetPath(relativePath);

    /// <summary>
    /// 判断路径是否为 HTML
    /// </summary>
    /// <param name="path">资源路径</param>
    /// <returns>是 HTML 时为真</returns>
    public static bool IsHtmlPath(string path) => IsHtmlPath(path.AsSpan());

    /// <summary>
    /// 判断路径是否为 HTML
    /// </summary>
    /// <param name="path">资源路径</param>
    /// <returns>是 HTML 时为真</returns>
    public static bool IsHtmlPath(ReadOnlySpan<char> path) =>
        path.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
        || path.EndsWith(".htm", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 判断路径是否为样式表
    /// </summary>
    /// <param name="path">资源路径</param>
    /// <returns>是样式表时为真</returns>
    public static bool IsCssPath(string path) => IsCssPath(path.AsSpan());

    /// <summary>
    /// 判断路径是否为样式表
    /// </summary>
    /// <param name="path">资源路径</param>
    /// <returns>是样式表时为真</returns>
    public static bool IsCssPath(ReadOnlySpan<char> path) =>
        path.EndsWith(".css", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 判断路径末段是否为已知静态资源扩展名
    /// </summary>
    /// <param name="path">资源路径</param>
    /// <returns>扩展名在内容类型表中时为真</returns>
    public static bool HasStaticAssetExtension(string path) =>
        FurionFrontendContentTypes.Provider.TryGetContentType(path, out _);

    /// <summary>
    /// 判断缺失路径是否前端路由
    /// </summary>
    /// <param name="relativePath">相对路径</param>
    /// <returns>是前端路由时为真</returns>
    public static bool IsFrontendRoutePath(string relativePath) =>
        relativePath.Length > 0
        && !IsDeniedAssetPath(relativePath)
        && !HasStaticAssetExtension(StripPrecompressedSuffix(relativePath));
}
