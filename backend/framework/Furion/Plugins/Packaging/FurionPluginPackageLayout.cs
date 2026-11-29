// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;

namespace Furion.Plugins.Packaging;

/// <summary>
/// 按包布局解析插件入口相对路径
/// </summary>
/// <remarks>
/// 入口文件可平铺在包根，也可放在 <c>lib</c> 分层目录。
/// 声明目标框架时优先用兼容的层目录，找不到再回退包根平铺。
/// </remarks>
internal static class FurionPluginPackageLayout
{
    /// <summary>
    /// 解析包内入口相对路径
    /// </summary>
    /// <param name="manifest">插件清单</param>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="entry">清单声明的入口相对路径，可为空</param>
    /// <returns>入口相对安装目录的路径，无入口时为空</returns>
    /// <exception cref="ArgumentNullException">清单或安装目录为空时抛出</exception>
    /// <exception cref="FurionPluginVersionException">声明目标框架但无兼容层且包根无平铺入口时抛出</exception>
    /// <exception cref="FurionPluginPackageException">包内找不到入口文件时抛出</exception>
    internal static string? ResolveEntry(FurionPluginManifest manifest, string installPath, string? entry)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        if (entry is null)
        {
            return null;
        }

        if (manifest.TargetFrameworks.Count == 0)
        {
            return ResolveUndeclaredLayoutEntry(installPath, entry);
        }

        var hostTargetFramework = FurionPluginTargetFramework.ResolveHostTargetFramework();
        var flatEntry = Path.Combine(installPath,
            entry.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar));
        var candidates = manifest.TargetFrameworks.Where(targetFramework =>
            FurionPluginTargetFramework.IsCompatible(targetFramework, hostTargetFramework)).ToList();
        if (candidates.Count == 0)
        {
            if (File.Exists(flatEntry))
            {
                return entry;
            }

            throw FurionPluginVersionException.RuntimeIncompatible(manifest.Id, manifest.TargetFrameworks,
                hostTargetFramework);
        }

        foreach (var targetFramework in candidates
                     .OrderBy(targetFramework =>
                         FurionPluginTargetFramework.GetPriority(targetFramework, hostTargetFramework))
                     .ThenByDescending(FurionPluginTargetFramework.GetMajorVersion)
                     .ThenBy(targetFramework => targetFramework, StringComparer.Ordinal))
        {
            var layered = ResolveLayeredEntry(installPath, targetFramework, entry);
            if (layered is not null)
            {
                return layered;
            }
        }

        return File.Exists(flatEntry)
            ? entry
            : throw FurionPluginPackageException.InvalidPackage(
                $"Entry file '{entry}' is not present in the installed package; rebuild the package with the entry assembly included.");
    }

    /// <summary>
    /// 在目标框架层目录里解析入口
    /// </summary>
    /// <remarks>
    /// 目标框架目录名不区分大小写。
    /// 入口文件名在区分大小写的文件系统上必须与磁盘一致。
    /// </remarks>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="targetFramework">目标框架目录名</param>
    /// <param name="entry">清单入口相对路径</param>
    /// <returns>入口相对安装目录的路径，未命中时为空</returns>
    private static string? ResolveLayeredEntry(string installPath, string targetFramework, string entry)
    {
        var libraryRoot = Path.Combine(installPath, FurionPackageEntryPaths.LayoutRootName);
        if (!Directory.Exists(libraryRoot))
        {
            return null;
        }

        var frameworkDirectory = Directory.EnumerateDirectories(libraryRoot)
            .FirstOrDefault(directory =>
                string.Equals(Path.GetFileName(directory), targetFramework, StringComparison.OrdinalIgnoreCase));
        if (frameworkDirectory is null)
        {
            return null;
        }

        var candidate = Path.Combine(frameworkDirectory,
            entry.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(candidate)
            ? Path.GetRelativePath(installPath, candidate).Replace('\\', '/')
            : null;
    }

    /// <summary>
    /// 解析未声明目标框架时的入口路径
    /// </summary>
    /// <remarks>
    /// 命中多个时取相对路径序数最小的那个。
    /// </remarks>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="entry">清单声明的入口相对路径</param>
    /// <returns>入口相对安装目录的路径</returns>
    /// <exception cref="FurionPluginPackageException">包内找不到入口文件时抛出</exception>
    private static string ResolveUndeclaredLayoutEntry(string installPath, string entry)
    {
        var normalizedEntry = entry.Replace('\\', '/');
        var candidates = new List<string>();
        var flatPath = Path.Combine(installPath, normalizedEntry.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(flatPath))
        {
            candidates.Add(normalizedEntry);
        }

        var libraryRoot = Path.Combine(installPath, FurionPackageEntryPaths.LayoutRootName);
        if (Directory.Exists(libraryRoot))
        {
            foreach (var frameworkDirectory in Directory.EnumerateDirectories(libraryRoot))
            {
                var layeredEntry = $"{FurionPackageEntryPaths.LayoutRootName}/{Path.GetFileName(frameworkDirectory)}/{normalizedEntry}";
                var layeredPath = Path.Combine(frameworkDirectory, normalizedEntry.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(layeredPath))
                {
                    candidates.Add(layeredEntry);
                }
            }
        }

        var matches = FurionPackageEntryPaths.Resolve(candidates, normalizedEntry, null);
        return matches.Count > 0
            ? matches[0]
            : throw FurionPluginPackageException.InvalidPackage(
                $"Entry file '{entry}' is not present in the installed package; rebuild the package with the entry assembly included.");
    }
}
