// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Frontend;

/// <summary>
/// 插件前端文件的内容类型表
/// </summary>
/// <remarks>
/// 按文件扩展名给出内容类型，文本类带上 utf-8 字符集。
/// 认不出的扩展名按二进制流处理。
/// </remarks>
internal static class FurionFrontendContentTypes
{
    /// <summary>
    /// HTML 内容类型
    /// </summary>
    internal const string HtmlContentType = "text/html; charset=utf-8";

    /// <summary>
    /// 未知扩展名的默认内容类型
    /// </summary>
    internal const string DefaultContentType = "application/octet-stream";

    /// <summary>
    /// 内容类型提供器
    /// </summary>
    internal static FileExtensionContentTypeProvider Provider { get; } = Create();

    /// <summary>
    /// 创建内容类型提供器
    /// </summary>
    /// <returns>内容类型提供器</returns>
    private static FileExtensionContentTypeProvider Create()
    {
        var provider = new FileExtensionContentTypeProvider
        {
            Mappings =
            {
                [".html"] = HtmlContentType,
                [".htm"] = HtmlContentType,
                [".js"] = "text/javascript; charset=utf-8",
                [".mjs"] = "text/javascript; charset=utf-8",
                [".cjs"] = "text/javascript; charset=utf-8",
                [".css"] = "text/css; charset=utf-8",
                [".json"] = "application/json; charset=utf-8",
                [".webmanifest"] = "application/manifest+json; charset=utf-8",
                [".avif"] = "image/avif",
                [".wasm"] = "application/wasm"
            }
        };
        return provider;
    }

    /// <summary>
    /// 按扩展名解析内容类型
    /// </summary>
    /// <param name="path">资源路径</param>
    /// <returns>内容类型，未知扩展名按二进制流</returns>
    internal static string Resolve(string path) => Provider.TryGetContentType(path, out var contentType)
        ? contentType
        : DefaultContentType;
}
