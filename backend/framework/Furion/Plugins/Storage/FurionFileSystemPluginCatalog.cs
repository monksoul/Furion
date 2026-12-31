// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Plugins.Storage;

/// <summary>
/// 文件系统插件目录，按标识查找插件包
/// </summary>
/// <remarks>
/// 目录不存在时按空目录处理。
/// 读不了或清单非法的包跳过，注入日志记录器时记警告。
/// 被跳过的包作为依赖安装时会报错。
/// </remarks>
internal sealed class FurionFileSystemPluginCatalog : IFurionPluginCatalog
{
    /// <summary>
    /// 按插件标识索引的包路径
    /// </summary>
    private readonly Dictionary<string, string> _packages = new(StringComparer.Ordinal);

    /// <summary>
    /// 日志记录器，空时不记跳过警告
    /// </summary>
    private readonly ILogger<FurionFileSystemPluginCatalog>? _logger;

    /// <summary>
    /// 初始化文件系统插件目录
    /// </summary>
    /// <param name="directory">包目录</param>
    /// <param name="logger">日志记录器，默认空，空时不记跳过警告</param>
    /// <exception cref="ArgumentNullException">目录为空时抛出</exception>
    /// <exception cref="ArgumentException">目录为空或只含空白时抛出</exception>
    /// <exception cref="IOException">包目录无法枚举时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">包目录没有读取权限时抛出</exception>
    public FurionFileSystemPluginCatalog(string directory, ILogger<FurionFileSystemPluginCatalog>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        _logger = logger;
        if (!Directory.Exists(directory))
        {
            return;
        }

        var packagePaths = Directory.EnumerateFiles(directory, "*" + FurionDefaults.PluginPackageExtension)
            .OrderBy(static path => path, StringComparer.Ordinal)
            .Concat(Directory.EnumerateFiles(directory, "*.zip").OrderBy(static path => path, StringComparer.Ordinal));
        foreach (var packagePath in packagePaths)
        {
            try
            {
                using var packageStream = File.OpenRead(packagePath);
                FurionPluginPackageReader.EnsureEntryCountWithinLimit(packageStream);
                using var archive = new ZipArchive(packageStream, ZipArchiveMode.Read, leaveOpen: false);
                var manifest = FurionPluginPackageReader.ReadManifest(archive);
                _ = _packages.TryAdd(manifest.Id, packagePath);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger?.LogWarning(exception, "Skipped unreadable or invalid plugin package at {PackagePath}.", packagePath);
            }
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="IOException">包文件已不存在或读取失败时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">包文件没有读取权限时抛出</exception>
    public Task<Stream?> OpenPackageAsync(string pluginId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        return Task.FromResult<Stream?>(_packages.TryGetValue(pluginId, out var packagePath) ? File.OpenRead(packagePath) : null);
    }
}
