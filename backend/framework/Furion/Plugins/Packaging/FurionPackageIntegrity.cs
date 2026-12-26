// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Plugins.Storage;
using System.Security.Cryptography;

namespace Furion.Plugins.Packaging;

/// <summary>
/// 插件包完整性校验
/// </summary>
/// <remarks>
/// 激活时校验安装目录的全部登记文件。
/// 文件缺失、哈希不符或多出未登记的可装载文件都算失败，默认拒绝激活。
/// 失败时给出首个不匹配或未登记文件的相对路径。
/// </remarks>
internal static class FurionPackageIntegrity
{
    /// <summary>
    /// 完整性目录名
    /// </summary>
    private const string DirectoryName = "integrity";

    /// <summary>
    /// 计算哈希表路径
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>哈希表文件路径</returns>
    /// <exception cref="ArgumentException">插件标识非法或解析到完整性目录之外时抛出</exception>
    internal static string GetFilePath(FurionOptions options, IHostEnvironment environment, string pluginId)
    {
        if (!FurionPluginIds.IsValid(pluginId))
        {
            throw new ArgumentException($"Plugin id '{pluginId}' is not a valid plugin identifier.", nameof(pluginId));
        }

        var root = Path.Combine(environment.ContentRootPath, options.PluginHost.DataDirectory, DirectoryName);
        var path = Path.Combine(root, pluginId + ".json");
        return !FurionPluginPaths.IsWithin(root, path)
            ? throw new ArgumentException($"Plugin id '{pluginId}' resolves outside the integrity directory.",
                nameof(pluginId))
            : path;
    }

    /// <summary>
    /// 计算并保存包哈希表
    /// </summary>
    /// <param name="archive">插件包归档</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">包为空时抛出</exception>
    internal static async Task WriteAsync(ZipArchive archive, string pluginId, FurionOptions options,
        IHostEnvironment environment, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(archive);
        var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name))
            {
                continue;
            }

            await using var stream = await entry.OpenAsync(cancellationToken);
            hashes[entry.FullName.Replace('\\', '/')] =
                Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken));
        }

        await SaveAsync(GetFilePath(options, environment, pluginId), hashes, cancellationToken);
    }

    /// <summary>
    /// 计算并保存安装目录哈希表
    /// </summary>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="cancellationToken">取消令牌</param>
    internal static async Task WriteFromDirectoryAsync(string installPath, string pluginId, FurionOptions options,
        IHostEnvironment environment, CancellationToken cancellationToken)
    {
        var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var fullRoot = Path.GetFullPath(installPath);
        foreach (var file in Directory.EnumerateFiles(fullRoot, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(fullRoot, file).Replace('\\', '/');
            await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read,
                bufferSize: 64 * 1024, useAsync: true);
            hashes[relative] = Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken));
        }

        await SaveAsync(GetFilePath(options, environment, pluginId), hashes, cancellationToken);
    }

    /// <summary>
    /// 加载哈希表
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>哈希表，文件缺失或损坏时为空</returns>
    internal static Dictionary<string, string>? Load(FurionOptions options, IHostEnvironment environment,
        string pluginId) =>
        LoadFile(GetFilePath(options, environment, pluginId));

    /// <summary>
    /// 从指定路径加载哈希表
    /// </summary>
    /// <param name="path">哈希表文件绝对路径</param>
    /// <returns>哈希表，文件缺失或损坏时为空</returns>
    private static Dictionary<string, string>? LoadFile(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var table = FurionJsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
            if (table is null)
            {
                return null;
            }

            foreach (var key in table.Keys)
            {
                if (!FurionPluginPaths.IsSafeRelativePath(key))
                {
                    return null;
                }
            }

            return table;
        }
        catch (Exception ex) when (ex is FurionSerializationException or JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// 计算暂存升级副本哈希表路径
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>暂存副本哈希表绝对路径</returns>
    /// <exception cref="ArgumentException">插件标识非法或解析到完整性目录之外时抛出</exception>
    internal static string GetStagedFilePath(FurionOptions options, IHostEnvironment environment, string pluginId) =>
        GetFilePath(options, environment, pluginId) + ".staged";

    /// <summary>
    /// 保存暂存升级副本的预期哈希表
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    internal static async Task CopyCurrentToStagedAsync(FurionOptions options, IHostEnvironment environment,
        string pluginId, CancellationToken cancellationToken)
    {
        var table = Load(options, environment, pluginId);
        if (table is null)
        {
            return;
        }

        await SaveAsync(GetStagedFilePath(options, environment, pluginId), table, cancellationToken);
    }

    /// <summary>
    /// 加载暂存升级副本的预期哈希表
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>哈希表，文件缺失或损坏时为空</returns>
    internal static Dictionary<string, string>? LoadStaged(FurionOptions options, IHostEnvironment environment,
        string pluginId) =>
        LoadFile(GetStagedFilePath(options, environment, pluginId));

    /// <summary>
    /// 删除暂存升级副本的预期哈希表
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="pluginId">插件标识</param>
    internal static void RemoveStaged(FurionOptions options, IHostEnvironment environment, string pluginId)
    {
        var path = GetStagedFilePath(options, environment, pluginId);
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// 校验文件哈希
    /// </summary>
    /// <remarks>
    /// 覆盖清单、入口文件与哈希表登记的全部文件。
    /// 安装目录多出未登记的可装载文件也算不匹配。
    /// </remarks>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="entryFile">入口程序集相对路径，为空时只校验清单与表内文件</param>
    /// <param name="table">哈希表</param>
    /// <param name="mismatch">首个不匹配或未登记文件的相对路径，全匹配时为空</param>
    /// <returns>是否全部匹配</returns>
    internal static bool Verify(string installPath, string? entryFile, IReadOnlyDictionary<string, string> table,
        out string? mismatch)
    {
        var lookup = BuildLookup(table);
        if (!CheckFile(installPath, FurionDefaults.ManifestFileName, lookup, out mismatch))
        {
            return false;
        }

        if (entryFile is not null && !CheckFile(installPath, entryFile, lookup, out mismatch))
        {
            return false;
        }

        var registered = table.Keys
            .Where(key => !string.Equals(key, FurionDefaults.ManifestFileName, StringComparison.OrdinalIgnoreCase)
                          && !string.Equals(key, entryFile, StringComparison.Ordinal))
            .ToArray();
        var mismatches = new string?[registered.Length];
        var errors = new ExceptionDispatchInfo?[registered.Length];
        Parallel.For(0, registered.Length, s_verificationParallelism, index =>
        {
            var key = registered[index];
            try
            {
                if (CheckFile(installPath, key, lookup, out var fileMismatch))
                {
                    mismatches[index] = null;
                }
                else
                {
                    mismatches[index] = fileMismatch ?? key;
                }
            }
            catch (Exception exception)
            {
                errors[index] = ExceptionDispatchInfo.Capture(exception);
            }
        });

        for (var index = 0; index < registered.Length; index++)
        {
            if (errors[index] is { } error)
            {
                error.Throw();
            }

            if (mismatches[index] is { } failed)
            {
                mismatch = failed;
                return false;
            }
        }

        var extra = FindExtraLoadableFile(installPath, lookup);
        if (extra is not null)
        {
            mismatch = extra;
            return false;
        }

        mismatch = null;
        return true;
    }

    /// <summary>
    /// 按平台路径口径建哈希表索引
    /// </summary>
    /// <param name="table">哈希表</param>
    /// <returns>按键查找的哈希表</returns>
    private static Dictionary<string, string> BuildLookup(IReadOnlyDictionary<string, string> table)
    {
        var lookup = new Dictionary<string, string>(table.Count, PathComparer);
        foreach (var pair in table)
        {
            lookup[pair.Key] = pair.Value;
        }

        return lookup;
    }

    /// <summary>
    /// 校验文件哈希的并发上限
    /// </summary>
    /// <remarks>
    /// 随处理器核数变化，最小 4，最大 32。
    /// </remarks>
    private static readonly ParallelOptions s_verificationParallelism = new()
    {
        MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount * 2, 4, 32)
    };

    /// <summary>
    /// 会影响装载面的文件后缀
    /// </summary>
    private static readonly string[] s_loadableSuffixes =
    [
        ".dll",
        ".exe",
        ".so",
        ".dylib",
        ".winmd",
        ".deps.json",
        ".runtimeconfig.json",
        ".runtimeconfig.dev.json"
    ];

    /// <summary>
    /// 路径比较器
    /// </summary>
    /// <remarks>
    /// Windows 不区分大小写，其他平台区分。
    /// </remarks>
    private static StringComparer PathComparer => OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    /// <summary>
    /// 查找未登记的可装载文件
    /// </summary>
    /// <remarks>
    /// 只看可装载文件，数据文件不参与校验。
    /// 安装目录不存在时按没有新增处理。
    /// </remarks>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="lookup">哈希表索引</param>
    /// <returns>首个未登记可装载文件路径，没有时为空</returns>
    private static string? FindExtraLoadableFile(string installPath, IReadOnlyDictionary<string, string> lookup)
    {
        var fullRoot = Path.GetFullPath(installPath);
        if (!Directory.Exists(fullRoot))
        {
            return null;
        }

        foreach (var file in Directory.EnumerateFiles(fullRoot, "*", SearchOption.AllDirectories))
        {
            if (!s_loadableSuffixes.Any(suffix => file.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var relative = Path.GetRelativePath(fullRoot, file).Replace('\\', '/');
            if (!lookup.ContainsKey(relative))
            {
                return relative;
            }
        }

        return null;
    }

    /// <summary>
    /// 校验单个登记文件
    /// </summary>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="relativePath">相对安装目录的路径，包内用正斜杠</param>
    /// <param name="lookup">哈希表索引</param>
    /// <param name="mismatch">不匹配时回填这个相对路径</param>
    /// <returns>匹配时为真</returns>
    private static bool CheckFile(string installPath, string relativePath, IReadOnlyDictionary<string, string> lookup,
        out string? mismatch)
    {
        var normalized = relativePath.Replace('\\', '/');
        if (!lookup.TryGetValue(normalized, out var expected))
        {
            mismatch = normalized;
            return false;
        }

        if (!FurionPluginPaths.IsSafeRelativePath(normalized))
        {
            mismatch = relativePath;
            return false;
        }

        var fullPath = Path.Combine(installPath, normalized.Replace('/', Path.DirectorySeparatorChar));
        if (!FurionPluginPaths.IsWithin(installPath, fullPath) || !File.Exists(fullPath))
        {
            mismatch = relativePath;
            return false;
        }

        var actual = ComputeFileHash(fullPath);
        if (!string.Equals(expected, actual, StringComparison.Ordinal))
        {
            mismatch = relativePath;
            return false;
        }

        mismatch = null;
        return true;
    }

    /// <summary>
    /// 删除哈希表
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="pluginId">插件标识</param>
    internal static void Remove(FurionOptions options, IHostEnvironment environment, string pluginId)
    {
        var path = GetFilePath(options, environment, pluginId);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// 用保存过的哈希表覆盖当前哈希表
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="content">要恢复的哈希表文件内容，空表示删除</param>
    /// <param name="cancellationToken">取消令牌</param>
    internal static async Task RestoreAsync(FurionOptions options, IHostEnvironment environment, string pluginId,
        byte[]? content, CancellationToken cancellationToken)
    {
        var path = GetFilePath(options, environment, pluginId);
        if (content is null)
        {
            Remove(options, environment, pluginId);
            return;
        }

        await WriteAtomicallyAsync(path, content, cancellationToken);
    }

    /// <summary>
    /// 保存哈希表
    /// </summary>
    /// <param name="path">哈希表文件路径</param>
    /// <param name="table">哈希表</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static Task SaveAsync(string path, IDictionary<string, string> table, CancellationToken cancellationToken)
    {
        var json = FurionJsonSerializer.Serialize(table, new JsonSerializerOptions { WriteIndented = true });
        return WriteAtomicallyAsync(path, Encoding.UTF8.GetBytes(json), cancellationToken);
    }

    /// <summary>
    /// 原子写文件
    /// </summary>
    /// <remarks>
    /// 进程中断只留临时文件，目标文件始终完整。
    /// </remarks>
    /// <param name="path">目标文件路径</param>
    /// <param name="content">要写入的字节</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static Task WriteAtomicallyAsync(string path, byte[] content, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(path)!;
        var dataDirectory = Path.GetDirectoryName(directory);
        return FurionAtomicFileWriter.WriteAsync(path, content, "plugin integrity", null, dataDirectory, cancellationToken);
    }

    /// <summary>
    /// 流式计算文件哈希
    /// </summary>
    /// <param name="fullPath">文件完整路径</param>
    /// <returns>大写十六进制哈希</returns>
    private static string ComputeFileHash(string fullPath)
    {
        using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 64 * 1024, useAsync: false);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
