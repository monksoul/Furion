// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Furion.Plugins.Loading;

/// <summary>
/// 共享契约程序集集合
/// </summary>
/// <remarks>
/// 契约装进默认上下文后不能更换，文件被替换时抛异常。
/// 契约名归首个声明的插件所有，提供者卸载后释放。
/// 宿主与共享框架提供的程序集名不能登记为契约。
/// </remarks>
internal static class FurionSharedContracts
{
    /// <summary>
    /// 契约程序集简单名里不允许出现的字符
    /// </summary>
    private static readonly SearchValues<char> s_invalidContractNameChars = SearchValues.Create("*?\\/:\"<>|");

    /// <summary>
    /// 按插件归属的契约桶
    /// </summary>
    private static readonly ConcurrentDictionary<string, FurionContractBucket> s_buckets = new(StringComparer.Ordinal);

    /// <summary>
    /// 契约程序集装载锁
    /// </summary>
    /// <remarks>
    /// 同一契约名并发时只装载一次。
    /// </remarks>
    private static readonly Lock s_loadLock = new();

    /// <summary>
    /// 默认上下文已装载程序集按名缓存
    /// </summary>
    private static readonly ConcurrentDictionary<string, Assembly> s_loadedCache = new(StringComparer.Ordinal);

    /// <summary>
    /// 默认上下文已装载契约的程序集全名
    /// </summary>
    /// <remarks>
    /// 契约程序集装入默认上下文后不可卸载，换了另一个程序集就只能重启宿主。
    /// 身份按程序集全名判定。
    /// </remarks>
    private static readonly ConcurrentDictionary<string, string> s_loadedNames = new(StringComparer.Ordinal);

    /// <summary>
    /// 契约名到定位信息的当前快照
    /// </summary>
    /// <remarks>
    /// 值为空表示这个契约已登记但当前没有定位目录。
    /// </remarks>
    private static volatile ContractView s_current = ContractView.Empty;

    /// <summary>
    /// 契约名与提供者目录到程序集路径的缓存
    /// </summary>
    private static readonly Dictionary<(string Directory, string Name), string?> s_resolvedPaths = [];

    /// <summary>
    /// 契约路径缓存锁
    /// </summary>
    private static readonly Lock s_pathCacheLock = new();

    /// <summary>
    /// 契约视图重建锁
    /// </summary>
    private static readonly Lock s_rebuildLock = new();

    /// <summary>
    /// 判断程序集名是否为共享契约
    /// </summary>
    /// <param name="name">程序集简单名</param>
    /// <returns>是共享契约时返回真</returns>
    internal static bool Contains(string name) => s_current.Directories.ContainsKey(name);

    /// <summary>
    /// 登记归属插件的契约名并重建合并视图
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="contracts">契约程序集简单名清单</param>
    /// <param name="installPath">归属插件安装目录，空表示沿用已有定位目录</param>
    /// <exception cref="ArgumentNullException">插件标识或契约清单为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白，或契约名不能作为文件名时抛出</exception>
    /// <exception cref="FurionPluginPackageException">契约名已归其他插件所有，或由宿主与共享框架提供时抛出</exception>
    internal static void Refresh(string pluginId, IReadOnlyList<string> contracts, string? installPath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(contracts);
        if (contracts.Count == 0)
        {
            Remove(pluginId);
            return;
        }

        foreach (var name in contracts)
        {
            if (!IsContractFileName(name))
            {
                throw new ArgumentException(
                    $"Contract assembly name '{name}' is not a plain file name; wildcards, path separators and characters invalid in file names are rejected.",
                    nameof(contracts));
            }

            if (FurionHostAssemblyNames.IsHostProvided(name))
            {
                throw FurionPluginPackageException.InvalidManifest(
                    [$"sharedContracts entry '{name}' is provided by the host or the shared framework and cannot be registered as a plugin shared contract."]);
            }
        }

        lock (s_rebuildLock)
        {
            EnsureContractNamesOwnedBy(pluginId, contracts);
            var existing = s_buckets.GetValueOrDefault(pluginId);
            var directory = string.IsNullOrWhiteSpace(installPath) ? existing?.Directory : installPath;
            s_buckets[pluginId] = new FurionContractBucket(contracts.ToFrozenSet(StringComparer.Ordinal), directory);
            if (existing is not null)
            {
                ForgetResolvedPaths(existing.Directory);
            }

            if (!string.Equals(existing?.Directory, directory, StringComparison.Ordinal))
            {
                ForgetResolvedPaths(directory);
            }

            RebuildCore();
        }
    }

    /// <summary>
    /// 移除归属插件的契约名并重建合并视图
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    internal static void Remove(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        lock (s_rebuildLock)
        {
            if (!s_buckets.TryRemove(pluginId, out var removed))
            {
                return;
            }

            ForgetResolvedPaths(removed.Directory);
            RebuildCore();
        }
    }

    /// <summary>
    /// 按归属插件预装载契约程序集
    /// </summary>
    /// <remarks>
    /// 已装载同名契约时比对程序集全名，源文件换版本即拒绝本次激活。
    /// 宿主已提供的程序集按宿主副本解析，不要求插件目录携带同名文件。
    /// </remarks>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="pluginDirectory">本次装载的插件目录</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="FurionSharedContractException">契约程序集缺失或源文件已被替换时抛出</exception>
    internal static void Preload(string pluginId, string pluginDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (!s_buckets.TryGetValue(pluginId, out var bucket))
        {
            return;
        }

        foreach (var name in bucket.Contracts)
        {
            if (FurionHostAssemblyNames.IsHostAvailable(name))
            {
                continue;
            }

            var path = FindPath(name, pluginDirectory) ?? throw new FurionSharedContractException(name, pluginId);

            if ((s_loadedNames.TryGetValue(name, out var expected) && ReadAssemblyName(path) is { } current &&
                 !string.Equals(current, expected, StringComparison.Ordinal)) ||
                (FindLoaded(name) is { } alreadyLoaded && ReadAssemblyName(path) is { } diskIdentity &&
                 !string.Equals(alreadyLoaded.FullName, diskIdentity, StringComparison.Ordinal)))
            {
                throw FurionSharedContractException.Changed(name);
            }

            if (Resolve(name, pluginDirectory) is null)
            {
                throw new FurionSharedContractException(name, pluginId);
            }
        }
    }

    /// <summary>
    /// 按名解析共享契约程序集
    /// </summary>
    /// <remarks>
    /// 宿主已提供的程序集按宿主副本返回，插件自带同名列不会进入默认上下文。
    /// </remarks>
    /// <param name="name">程序集简单名</param>
    /// <param name="pluginDirectory">优先探测的插件目录，可为空</param>
    /// <returns>默认上下文中的程序集，找不到时为空</returns>
    /// <exception cref="ArgumentNullException">程序集简单名为空时抛出</exception>
    /// <exception cref="ArgumentException">程序集简单名为空或只含空白时抛出</exception>
    /// <exception cref="FurionSharedContractException">已加载程序集的标识与登记时不一致时抛出</exception>
    internal static Assembly? Resolve(string name, string? pluginDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (FurionHostAssemblyNames.TryGetHostAssembly(name, out var hostAssembly))
        {
            return hostAssembly;
        }

        if (FindLoaded(name) is { } loaded)
        {
            if (s_loadedNames.TryGetValue(name, out var expectedIdentity) &&
                !string.Equals(loaded.FullName, expectedIdentity, StringComparison.Ordinal))
            {
                throw FurionSharedContractException.Changed(name);
            }

            return loaded;
        }

        var path = FindPath(name, pluginDirectory);
        if (path is null)
        {
            return null;
        }

        lock (s_loadLock)
        {
            if (FindLoaded(name) is { } concurrent)
            {
                return concurrent;
            }

            var (content, identity) = ReadAssemblyFile(path);
            if (s_loadedNames.TryGetValue(name, out var expected) && identity is not null &&
                !string.Equals(expected, identity, StringComparison.Ordinal))
            {
                throw FurionSharedContractException.Changed(name);
            }

            if (identity is not null)
            {
                s_loadedNames[name] = identity;
            }

            using var image = new MemoryStream(content, writable: false);
            return AssemblyLoadContext.Default.LoadFromStream(image);
        }
    }

    /// <summary>
    /// 读取契约程序集的程序集全名
    /// </summary>
    /// <param name="path">程序集文件路径</param>
    /// <returns>程序集全名，读不到时为空</returns>
    private static string? ReadAssemblyName(string path)
    {
        try
        {
            return AssemblyName.GetAssemblyName(path).FullName;
        }
        catch (Exception exception) when (exception is IOException or BadImageFormatException
                                              or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// 在默认上下文中按名查找已装载程序集
    /// </summary>
    /// <param name="name">程序集简单名</param>
    /// <returns>已装载程序集，未装载时为空</returns>
    private static Assembly? FindLoaded(string name)
    {
        if (s_loadedCache.TryGetValue(name, out var cached))
        {
            return cached;
        }

        foreach (var assembly in AssemblyLoadContext.Default.Assemblies)
        {
            if (!string.Equals(assembly.GetName().Name, name, StringComparison.Ordinal))
            {
                continue;
            }

            s_loadedCache[name] = assembly;
            return assembly;
        }

        return null;
    }

    /// <summary>
    /// 定位契约程序集文件
    /// </summary>
    /// <param name="name">程序集简单名</param>
    /// <param name="pluginDirectory">优先探测的插件目录，可为空</param>
    /// <returns>文件完整路径，未命中时为空</returns>
    private static string? FindPath(string name, string? pluginDirectory)
    {
        if (!string.IsNullOrWhiteSpace(pluginDirectory) && EnumerateContractFile(pluginDirectory, name) is { } local)
        {
            return local;
        }

        return s_current.Paths.GetValueOrDefault(name);
    }

    /// <summary>
    /// 在指定根目录下枚举契约程序集文件
    /// </summary>
    /// <remarks>
    /// 覆盖平铺和 lib 分层两种包布局。
    /// 任一子目录不可读时本次定位落空，不抛异常。
    /// </remarks>
    /// <param name="root">根目录</param>
    /// <param name="name">程序集简单名</param>
    /// <returns>文件完整路径，未命中时为空</returns>
    private static string? EnumerateContractFile(string root, string name)
    {
        if (!IsContractFileName(name) || !Directory.Exists(root))
        {
            return null;
        }

        try
        {
            foreach (var candidate in Directory.EnumerateFiles(root, name + ".dll", SearchOption.AllDirectories))
            {
                if (string.Equals(Path.GetFileName(candidate), name + ".dll", StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return null;
    }

    /// <summary>
    /// 判断契约程序集简单名能否安全当作文件名
    /// </summary>
    /// <remarks>
    /// 简单名只能是普通文件名，不含通配符与路径分隔符。
    /// </remarks>
    /// <param name="name">程序集简单名</param>
    /// <returns>可作为文件名使用返回真</returns>
    private static bool IsContractFileName(string name)
        => !string.IsNullOrWhiteSpace(name)
           && name.AsSpan().IndexOfAny(s_invalidContractNameChars) < 0
           && !name.Any(char.IsControl);

    /// <summary>
    /// 读取契约程序集文件与程序集全名
    /// </summary>
    /// <remarks>
    /// 读取完成后不持有文件句柄，安装目录可正常删除。
    /// </remarks>
    /// <param name="path">程序集文件路径</param>
    /// <returns>文件内容与程序集全名</returns>
    private static (byte[] Content, string? Identity) ReadAssemblyFile(string path)
    {
        var bytes = File.ReadAllBytes(path);
        using var metadataStream = new MemoryStream(bytes, writable: false);
        using var peReader = new PEReader(metadataStream);
        return (bytes, ReadAssemblyIdentity(peReader));
    }

    /// <summary>
    /// 读取程序集全名
    /// </summary>
    /// <param name="peReader">程序集读取器</param>
    /// <returns>程序集全名，没有元数据时为空</returns>
    private static string? ReadAssemblyIdentity(PEReader peReader)
    {
        if (!peReader.HasMetadata)
        {
            return null;
        }

        var metadata = peReader.GetMetadataReader();
        var definition = metadata.GetAssemblyDefinition();
        var identity = new AssemblyName
        {
            Name = metadata.GetString(definition.Name),
            Version = definition.Version
        };
        var culture = metadata.GetString(definition.Culture);
        if (culture.Length > 0)
        {
            identity.CultureName = culture;
        }

        if (!definition.PublicKey.IsNil)
        {
            identity.SetPublicKey(metadata.GetBlobBytes(definition.PublicKey));
        }

        return identity.FullName;
    }

    /// <summary>
    /// 确认契约名没有被其他插件占用
    /// </summary>
    /// <remarks>
    /// 当前插件重复声明自己已有的契约名照常放行。
    /// </remarks>
    /// <param name="pluginId">本次声明的插件标识</param>
    /// <param name="contracts">契约程序集简单名清单</param>
    /// <exception cref="ArgumentNullException">契约清单为空时抛出</exception>
    /// <exception cref="FurionPluginPackageException">契约名已归其他插件所有时抛出</exception>
    private static void EnsureContractNamesOwnedBy(string pluginId, IReadOnlyList<string> contracts)
    {
        ArgumentNullException.ThrowIfNull(contracts);
        var declared = contracts.ToFrozenSet(StringComparer.Ordinal);
        foreach (var pair in s_buckets)
        {
            if (string.Equals(pair.Key, pluginId, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var name in pair.Value.Contracts)
            {
                if (declared.Contains(name))
                {
                    throw FurionPluginPackageException.InvalidManifest(
                        [$"sharedContracts entry '{name}' is already owned by plugin '{pair.Key}'; a shared contract name has a single owner, so the current owner must be uninstalled before another plugin can declare it."]);
                }
            }
        }
    }

    /// <summary>
    /// 重建契约视图，调用方须持有重建锁
    /// </summary>
    /// <remarks>
    /// 同名契约取插件标识序最小的提供者。
    /// </remarks>
    private static void RebuildCore()
    {
        var ordered = new List<(string PluginId, FurionContractBucket Bucket)>(s_buckets.Count);
        foreach (var pair in s_buckets)
        {
            ordered.Add((pair.Key, pair.Value));
        }

        ordered.Sort(static (left, right) => string.CompareOrdinal(left.PluginId, right.PluginId));

        var view = new Dictionary<string, string?>(StringComparer.Ordinal);
        var paths = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (_, bucket) in ordered)
        {
            foreach (var name in bucket.Contracts)
            {
                if (view.TryGetValue(name, out var existing) && existing is not null)
                {
                    continue;
                }

                view[name] = bucket.Directory;
                paths[name] = ResolveContractPath(bucket.Directory, name);
            }
        }

        s_current = new ContractView(view, paths);
    }

    /// <summary>
    /// 定位契约程序集文件并缓存结果
    /// </summary>
    /// <param name="directory">提供者插件目录，空表示没有定位目录</param>
    /// <param name="name">契约程序集简单名</param>
    /// <returns>程序集文件完整路径，未命中时为空</returns>
    private static string? ResolveContractPath(string? directory, string name)
    {
        if (directory is null)
        {
            return null;
        }

        lock (s_pathCacheLock)
        {
            if (s_resolvedPaths.TryGetValue((directory, name), out var cached))
            {
                return cached;
            }
        }

        var resolved = EnumerateContractFile(directory, name);
        lock (s_pathCacheLock)
        {
            s_resolvedPaths[(directory, name)] = resolved;
        }

        return resolved;
    }

    /// <summary>
    /// 丢弃指定提供者目录的定位缓存
    /// </summary>
    /// <param name="directory">提供者插件目录，空时不做处理</param>
    private static void ForgetResolvedPaths(string? directory)
    {
        if (directory is null)
        {
            return;
        }

        lock (s_pathCacheLock)
        {
            foreach (var key in s_resolvedPaths.Keys
                         .Where(key => string.Equals(key.Directory, directory, StringComparison.Ordinal)).ToArray())
            {
                s_resolvedPaths.Remove(key);
            }
        }
    }

    /// <summary>
    /// 契约定位快照
    /// </summary>
    /// <param name="Directories">契约名到提供者目录</param>
    /// <param name="Paths">契约名到程序集绝对路径</param>
    private sealed record ContractView(
        IReadOnlyDictionary<string, string?> Directories,
        IReadOnlyDictionary<string, string?> Paths)
    {
        /// <summary>
        /// 空快照
        /// </summary>
        public static ContractView Empty { get; } = new(
            new Dictionary<string, string?>(StringComparer.Ordinal),
            new Dictionary<string, string?>(StringComparer.Ordinal));
    }
}
