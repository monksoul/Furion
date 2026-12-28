// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;

namespace Furion.Plugins.Manifest;

/// <summary>
/// 清单前端字段校验
/// </summary>
internal static partial class FurionPluginManifestParser
{
    /// <summary>
    /// 前端长期缓存路径声明上限
    /// </summary>
    private const int MaxFrontendImmutablePaths = 64;

    /// <summary>
    /// 前端根路径改写声明上限
    /// </summary>
    private const int MaxFrontendRewritePaths = 64;

    /// <summary>
    /// 校验前端声明
    /// </summary>
    /// <param name="manifest">插件清单</param>
    /// <param name="errors">错误清单</param>
    private static void ValidateFrontend(FurionPluginManifest manifest, List<string> errors)
    {
        if (manifest.Frontend is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(manifest.Frontend.Path))
        {
            errors.Add("Frontend 'path' is required.");
        }
        else if (!FurionPluginPaths.IsSafeRelativePath(manifest.Frontend.Path))
        {
            errors.Add(
                "Frontend 'path' must be a relative path to a subdirectory such as 'wwwroot'; the plugin install root and '..' segments are not allowed.");
        }

        if (string.IsNullOrWhiteSpace(manifest.Frontend.Entry))
        {
            errors.Add("Frontend 'entry' is required.");
        }
        else if (!FurionPluginPaths.IsSafeRelativePath(manifest.Frontend.Entry))
        {
            errors.Add("Frontend 'entry' must be a relative path without '..' segments.");
        }

        if (!string.IsNullOrEmpty(manifest.Frontend.BasePath) &&
            !FurionPluginPaths.IsSafeRelativePath(manifest.Frontend.BasePath))
        {
            errors.Add("Frontend 'basePath' must be a relative path without '..' segments.");
        }

        if (!string.IsNullOrEmpty(manifest.Frontend.CachePolicy)
            && manifest.Frontend.CachePolicy is not (FurionPluginFrontend.DefaultCachePolicy or FurionPluginFrontend.NoStoreCachePolicy))
        {
            errors.Add("Frontend 'cachePolicy' must be either 'default' or 'no-store'.");
        }

        if (manifest.Frontend.ImmutablePaths.Count > MaxFrontendImmutablePaths)
        {
            errors.Add(
                $"Frontend 'immutablePaths' has {manifest.Frontend.ImmutablePaths.Count} entries, at most {MaxFrontendImmutablePaths} are allowed.");
        }

        var immutablePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var immutablePath in manifest.Frontend.ImmutablePaths)
        {
            if (string.IsNullOrWhiteSpace(immutablePath)
                || immutablePath.Contains('\\')
                || immutablePath.Contains('#')
                || !FurionPluginPaths.IsSafeRelativePath(immutablePath))
            {
                errors.Add(
                    "Frontend 'immutablePaths' entries must be relative paths without leading slashes, backslashes, or '..' segments.");
                continue;
            }

            if (!immutablePaths.Add(immutablePath))
            {
                errors.Add($"Duplicate frontend immutable path '{immutablePath}'.");
            }
        }

        if (manifest.Frontend.RewritePaths.Count > MaxFrontendRewritePaths)
        {
            errors.Add(
                $"Frontend 'rewritePaths' has {manifest.Frontend.RewritePaths.Count} entries, at most {MaxFrontendRewritePaths} are allowed.");
        }

        var rewritePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rewritePath in manifest.Frontend.RewritePaths)
        {
            if (!IsValidRewritePath(rewritePath))
            {
                errors.Add(
                    "Frontend 'rewritePaths' entries must be root-absolute paths starting with '/', without '//', backslashes, whitespace, '?', '#' or '.'/'..' segments.");
                continue;
            }

            var key = rewritePath.Length > 1 ? rewritePath.TrimEnd('/') : rewritePath;
            if (!rewritePaths.Add(key))
            {
                errors.Add($"Duplicate frontend rewrite path '{rewritePath}'.");
            }
        }
    }

    /// <summary>
    /// 判断前端根路径改写声明是否合法
    /// </summary>
    /// <param name="path">根路径声明</param>
    /// <returns>合法时返回真</returns>
    private static bool IsValidRewritePath(string path)
    {
        if (string.IsNullOrEmpty(path)
            || path[0] != '/'
            || path.Contains("//", StringComparison.Ordinal)
            || path.Contains('\\')
            || path.Contains('?')
            || path.Contains('#'))
        {
            return false;
        }

        if (path.Length == 1)
        {
            return true;
        }

        var body = path.AsSpan(1).TrimEnd('/');
        foreach (var character in path)
        {
            if (char.IsWhiteSpace(character) || char.IsControl(character))
            {
                return false;
            }
        }

        while (!body.IsEmpty)
        {
            var separator = body.IndexOf('/');
            var segment = separator < 0 ? body : body[..separator];
            if (segment.IsEmpty || segment.SequenceEqual(".") || segment.SequenceEqual(".."))
            {
                return false;
            }

            if (separator < 0)
            {
                break;
            }

            body = body[(separator + 1)..];
        }

        return true;
    }
}

