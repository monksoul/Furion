// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc.ViewFeatures;
using System.Buffers.Text;
using System.Security.Cryptography;

namespace Furion.Web.Frontend;

/// <summary>
/// 插件静态文件的版本号提供器
/// </summary>
/// <remarks>
/// 给插件静态文件地址补内容版本号，文件内容变了版本号才变。
/// 浏览器按地址缓存，版本号变化即重新下载。
/// 读取不持有文件句柄。
/// </remarks>
internal sealed class FurionPluginFileVersionProvider : IFileVersionProvider
{
    /// <summary>
    /// 缓存清扫的条目数阈值
    /// </summary>
    private const int CacheSweepThreshold = 4096;

    /// <summary>
    /// 两次清扫之间至少间隔的插入次数
    /// </summary>
    private const int CacheSweepInterval = 512;

    /// <summary>
    /// 距上次清扫的插入次数
    /// </summary>
    private static int s_insertsSinceSweep;

    /// <summary>
    /// 默认文件版本提供器
    /// </summary>
    private readonly IFileVersionProvider _inner;

    /// <summary>
    /// 统一路由前缀
    /// </summary>
    private readonly string _routePrefix;

    /// <summary>
    /// 插件前端文件提供器
    /// </summary>
    private readonly FurionPluginMountFileProvider _pluginProvider;

    /// <summary>
    /// 根前端文件提供器，空表示未启用
    /// </summary>
    private readonly FurionRootMountFileProvider? _rootProvider;

    /// <summary>
    /// 插件资产版本缓存
    /// </summary>
    private readonly ConcurrentDictionary<string, CachedVersion> _pluginCache = new(StringComparer.Ordinal);

    /// <summary>
    /// 根前端资产版本缓存
    /// </summary>
    private readonly ConcurrentDictionary<string, CachedVersion> _rootCache = new(StringComparer.Ordinal);

    /// <summary>
    /// 初始化插件静态文件版本提供器
    /// </summary>
    /// <param name="inner">默认文件版本提供器</param>
    /// <param name="pluginProvider">插件前端文件提供器</param>
    /// <param name="rootProvider">根前端文件提供器，空表示根前端模块未启用</param>
    /// <param name="options">大脑配置，空时使用默认前缀</param>
    /// <exception cref="ArgumentNullException">默认文件版本提供器或插件前端文件提供器为空时抛出</exception>
    public FurionPluginFileVersionProvider(IFileVersionProvider inner, FurionPluginMountFileProvider pluginProvider, FurionRootMountFileProvider? rootProvider = null, FurionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        ArgumentNullException.ThrowIfNull(pluginProvider);
        _inner = inner;
        _pluginProvider = pluginProvider;
        _rootProvider = rootProvider;
        _routePrefix = options?.RoutePrefix ?? FurionDefaults.RoutePrefix;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">路径为空时抛出</exception>
    /// <exception cref="ArgumentException">路径为空或只含空白时抛出</exception>
    public string AddFileVersionToPath(PathString requestPathBase, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var prefix = _routePrefix + "/";
        var pathBase = requestPathBase.Value ?? string.Empty;
        var prefixedPath = pathBase + prefix;
        if (!path.StartsWith(prefixedPath, StringComparison.OrdinalIgnoreCase))
        {
            return AddRootFrontendVersion(requestPathBase, path) ?? _inner.AddFileVersionToPath(requestPathBase, path);
        }

        var subpath = TrimQuery(path[prefixedPath.Length..]);
        var version = ResolveVersion(subpath, _pluginProvider, _pluginCache);
        if (version is null)
        {
            return _inner.AddFileVersionToPath(requestPathBase, path);
        }

        var separator = path.Contains('?') ? '&' : '?';
        return path + separator + "v=" + version;
    }

    /// <summary>
    /// 按根前端资产计算版本地址
    /// </summary>
    /// <param name="requestPathBase">请求路径基址，宿主挂在子路径下时非空</param>
    /// <param name="path">请求路径</param>
    /// <returns>带版本地址，非根前端资产时为空</returns>
    private string? AddRootFrontendVersion(PathString requestPathBase, string path)
    {
        if (_rootProvider is null || !path.StartsWith('/') || path.StartsWith("//", StringComparison.Ordinal))
        {
            return null;
        }

        var pathBase = requestPathBase.Value ?? string.Empty;
        if (pathBase.Length > 0)
        {
            if (!path.StartsWith(pathBase, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            path = path[pathBase.Length..];
            if (!path.StartsWith('/'))
            {
                return null;
            }
        }

        var subpath = TrimQuery(path[1..]);
        var version = ResolveVersion(subpath, _rootProvider, _rootCache);
        if (version is null)
        {
            return null;
        }

        var separator = path.Contains('?') ? '&' : '?';
        return requestPathBase.Value + path + separator + "v=" + version;
    }

    /// <summary>
    /// 读取并按缓存复用资产版本号
    /// </summary>
    /// <param name="subpath">资产相对路径</param>
    /// <param name="provider">解析资产的文件提供器</param>
    /// <param name="cache">这个提供器对应的版本缓存</param>
    /// <returns>版本哈希字符串，资产不存在时为空</returns>
    private string? ResolveVersion(string subpath, IFileProvider provider, ConcurrentDictionary<string, CachedVersion> cache)
    {
        var fileInfo = provider.GetFileInfo(subpath);
        if (!fileInfo.Exists)
        {
            cache.TryRemove(subpath, out _);
            return null;
        }

        var lastModified = fileInfo.LastModified;
        var length = fileInfo.Length;
        if (cache.TryGetValue(subpath, out var cached)
            && cached.LastModified == lastModified
            && cached.Length == length)
        {
            return cached.Version;
        }

        var version = ComputeVersion(fileInfo);
        cache[subpath] = new CachedVersion(lastModified, length, version);
        if (cache.Count > CacheSweepThreshold && Interlocked.Increment(ref s_insertsSinceSweep) >= CacheSweepInterval)
        {
            Interlocked.Exchange(ref s_insertsSinceSweep, 0);
            SweepMissing(cache, provider);
        }

        return version;
    }

    /// <summary>
    /// 清扫缓存里已不存在的资产条目
    /// </summary>
    /// <param name="cache">版本缓存</param>
    /// <param name="provider">解析资产的文件提供器</param>
    private static void SweepMissing(ConcurrentDictionary<string, CachedVersion> cache, IFileProvider provider)
    {
        foreach (var pair in cache)
        {
            if (!provider.GetFileInfo(pair.Key).Exists)
            {
                cache.TryRemove(pair.Key, out _);
            }
        }
    }

    /// <summary>
    /// 去掉地址里的查询串与片段
    /// </summary>
    /// <param name="path">资产地址</param>
    /// <returns>纯资产相对路径</returns>
    private static string TrimQuery(string path)
    {
        var anchor = path.IndexOfAny(['?', '#']);
        return anchor >= 0 ? path[..anchor] : path;
    }

    /// <summary>
    /// 计算文件内容版本哈希
    /// </summary>
    /// <param name="fileInfo">文件信息</param>
    /// <returns>版本哈希字符串</returns>
    private static string ComputeVersion(IFileInfo fileInfo)
    {
        using var stream = fileInfo.CreateReadStream();
        using var sha256 = SHA256.Create();
        var hash = sha256.ComputeHash(stream);
        return Base64Url.EncodeToString(hash.AsSpan(0, 8));
    }

    /// <summary>
    /// 资产版本缓存条目
    /// </summary>
    /// <param name="LastModified">资产最后写入时间</param>
    /// <param name="Length">资产字节长度</param>
    /// <param name="Version">内容版本哈希</param>
    private readonly record struct CachedVersion(DateTimeOffset LastModified, long Length, string Version);
}
