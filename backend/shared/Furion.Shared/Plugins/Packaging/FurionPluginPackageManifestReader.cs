// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Plugins.Packaging;

/// <summary>
/// 从插件包读取包根清单
/// </summary>
/// <remarks>
/// 清单必须恰好一份且位于包根，按 UTF-8 读取。
/// </remarks>
internal static class FurionPluginPackageManifestReader
{
    /// <summary>
    /// 清单条目字节上限
    /// </summary>
    internal const long MaxManifestEntryBytes = 1024 * 1024;

    /// <summary>
    /// 从包流读取插件清单
    /// </summary>
    /// <param name="package">zip 包流</param>
    /// <returns>插件清单</returns>
    /// <exception cref="ArgumentNullException">包流为空时抛出</exception>
    /// <exception cref="FurionPluginPackageException">包非法、清单缺失或清单不合法时抛出</exception>
    internal static FurionPluginManifest ReadManifest(Stream package)
    {
        ArgumentNullException.ThrowIfNull(package);
        try
        {
            using var archive = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
            return ReadManifest(archive);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or NotSupportedException or ArgumentException)
        {
            throw FurionPluginPackageException.InvalidPackage("The package is not a valid zip archive: " + exception.Message);
        }
    }

    /// <summary>
    /// 从包归档读取插件清单
    /// </summary>
    /// <param name="archive">zip 归档</param>
    /// <returns>插件清单</returns>
    /// <exception cref="ArgumentNullException">归档为空时抛出</exception>
    /// <exception cref="FurionPluginPackageException">清单缺失、不在包根、重复或不合法时抛出</exception>
    internal static FurionPluginManifest ReadManifest(ZipArchive archive)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ZipArchiveEntry? entry = null;
        var rootManifests = 0;
        foreach (var candidate in archive.Entries)
        {
            var name = candidate.FullName.Replace('\\', '/');
            var separator = name.LastIndexOf('/');
            var atRoot = separator < 0;
            if (!string.Equals(atRoot ? name : name[(separator + 1)..], FurionDefaults.ManifestFileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!atRoot)
            {
                throw FurionPluginPackageException.InvalidPackage(
                    $"The package contains a nested {FurionDefaults.ManifestFileName} entry '{candidate.FullName}'; the manifest must live at the package root.");
            }

            rootManifests++;
            entry ??= candidate;
        }

        if (entry is null)
        {
            throw FurionPluginPackageException.ManifestNotFound();
        }

        if (rootManifests > 1)
        {
            throw FurionPluginPackageException.InvalidPackage(
                $"The package contains {rootManifests} {FurionDefaults.ManifestFileName} entries at its root; exactly one is allowed.");
        }

        switch (entry.Length)
        {
            case > MaxManifestEntryBytes:
                throw FurionPluginPackageException.InvalidPackage(
                    $"The {FurionDefaults.ManifestFileName} entry exceeds the {MaxManifestEntryBytes} byte limit.");
            case < 0:
                throw FurionPluginPackageException.InvalidPackage(
                    $"The {FurionDefaults.ManifestFileName} entry has no readable length.");
        }

        var length = (int)entry.Length;
        var buffer = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            using var stream = entry.Open();
            stream.ReadExactly(buffer, 0, length);
            return FurionPluginManifestParser.Parse(buffer.AsSpan(0, length));
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        {
            throw FurionPluginPackageException.InvalidPackage("The package manifest entry could not be read: " + exception.Message);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
