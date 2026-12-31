// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;
using System.Globalization;

namespace Furion.Plugins.Feeds;

/// <summary>
/// 插件包源清单的文件存储
/// </summary>
/// <remarks>
/// 清单位于大脑数据目录的 <c>feeds/sources.json</c>。
/// 写入使用原子替换，读取损坏文件时改名保留并返回空清单。
/// </remarks>
internal sealed class FurionPluginFeedSourceStore
{
    /// <summary>
    /// 源数量上限
    /// </summary>
    internal const int MaxSources = 64;

    /// <summary>
    /// 读写锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 清单文件完整路径
    /// </summary>
    private readonly string _path;

    /// <summary>
    /// 大脑数据目录
    /// </summary>
    private readonly string _dataDirectory;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger? _logger;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 初始化源清单存储
    /// </summary>
    /// <param name="dataDirectory">大脑数据目录</param>
    /// <param name="logger">日志记录器，默认空</param>
    /// <param name="timeProvider">时钟，默认空时取系统时钟</param>
    /// <exception cref="ArgumentException">数据目录为空时抛出</exception>
    public FurionPluginFeedSourceStore(string dataDirectory, ILogger? logger = null, TimeProvider? timeProvider = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        _dataDirectory = dataDirectory;
        _path = Path.Combine(dataDirectory, "feeds", "sources.json");
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>
    /// 读取全部源
    /// </summary>
    /// <returns>源清单，文件不存在或损坏时为空</returns>
    public IReadOnlyList<FurionPluginFeedSource> Read()
    {
        lock (_sync)
        {
            return ReadUnsafe();
        }
    }

    /// <summary>
    /// 覆盖写入全部源
    /// </summary>
    /// <param name="sources">源清单</param>
    /// <exception cref="ArgumentNullException">清单为空时抛出</exception>
    public void Write(IReadOnlyList<FurionPluginFeedSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        lock (_sync)
        {
            FurionAtomicFileWriter.Write(_path, new UTF8Encoding(false).GetBytes(FurionJsonSerializer.Serialize(sources)), "feed-sources", _logger, _dataDirectory);
        }
    }

    /// <summary>
    /// 在锁内读取源清单
    /// </summary>
    /// <returns>源清单，文件不存在或损坏时为空</returns>
    private IReadOnlyList<FurionPluginFeedSource> ReadUnsafe()
    {
        if (!File.Exists(_path))
        {
            return [];
        }

        try
        {
            var json = File.ReadAllText(_path);
            var sources = FurionJsonSerializer.Deserialize<List<FurionPluginFeedSource?>>(json);
            return sources is null
                ? []
                : sources.Where(IsValidSource).Select(static source => source!).ToArray();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or FurionSerializationException)
        {
            _logger?.LogWarning(exception, "The plugin feed source list could not be read and is treated as empty.");
            QuarantineCorruptFile();
            return [];
        }
    }

    /// <summary>
    /// 判断保存的源条目是否合法
    /// </summary>
    /// <param name="source">源条目</param>
    /// <returns>字段完整且类型与位置合法时返回真</returns>
    private static bool IsValidSource(FurionPluginFeedSource? source) =>
        source is not null
        && !string.IsNullOrWhiteSpace(source.Id)
        && !string.IsNullOrWhiteSpace(source.Name)
        && !string.IsNullOrWhiteSpace(source.Location)
        && IsValidLocation(source);

    /// <summary>
    /// 判断源类型与位置是否合法
    /// </summary>
    /// <param name="source">源条目</param>
    /// <returns>类型与位置合法时返回真</returns>
    private static bool IsValidLocation(FurionPluginFeedSource source)
    {
        if (source.Kind == FurionPluginFeedAdministration.LocalKind)
        {
            return true;
        }

        return source.Kind == FurionPluginFeedAdministration.HttpKind
            && Uri.TryCreate(source.Location, UriKind.Absolute, out var uri)
            && FurionPluginFeedProtocol.IsHttp(uri);
    }

    /// <summary>
    /// 把损坏的源清单改名保留
    /// </summary>
    private void QuarantineCorruptFile()
    {
        try
        {
            File.Move(_path, _path + ".corrupt-" + _timeProvider.GetUtcNow().UtcDateTime.Ticks.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger?.LogWarning(exception, "The corrupt plugin feed source list could not be renamed.");
        }
    }
}
