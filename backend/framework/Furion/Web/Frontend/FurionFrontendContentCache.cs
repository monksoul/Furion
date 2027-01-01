// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;

namespace Furion.Web.Frontend;

/// <summary>
/// 前端动态生成内容的字节预算缓存
/// </summary>
/// <remarks>
/// 条目按最近最少使用顺序淘汰。
/// 缓存键以插件标识加斜杠开头，可按插件整批清除。
/// </remarks>
internal sealed class FurionFrontendContentCache
{
    /// <summary>
    /// 缓存条数上限
    /// </summary>
    private const int MaxEntries = 512;

    /// <summary>
    /// 缓存读写锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 缓存键到链表节点的索引
    /// </summary>
    private readonly Dictionary<string, LinkedListNode<Entry>> _entries = new(StringComparer.Ordinal);

    /// <summary>
    /// 最近使用顺序链表，头部最新
    /// </summary>
    private readonly LinkedList<Entry> _lru = new();

    /// <summary>
    /// 缓存内容总字节预算
    /// </summary>
    private readonly long _maxBytes;

    /// <summary>
    /// 当前占用的字节数
    /// </summary>
    private long _bytes;

    /// <summary>
    /// 初始化缓存
    /// </summary>
    /// <param name="maxBytes">总字节预算</param>
    /// <exception cref="ArgumentOutOfRangeException">字节预算不是正数时抛出</exception>
    public FurionFrontendContentCache(long maxBytes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, 1);
        _maxBytes = maxBytes;
    }

    /// <summary>
    /// 当前缓存的条目数
    /// </summary>
    internal int Count
    {
        get
        {
            lock (_sync)
            {
                return _entries.Count;
            }
        }
    }

    /// <summary>
    /// 当前缓存内容占用的字节数
    /// </summary>
    internal long Bytes
    {
        get
        {
            lock (_sync)
            {
                return _bytes;
            }
        }
    }

    /// <summary>
    /// 读取缓存条目并按最近使用顺序提升
    /// </summary>
    /// <param name="key">缓存键</param>
    /// <param name="lastModified">源文件最后修改时间</param>
    /// <param name="length">源文件长度</param>
    /// <param name="content">命中时的缓存内容</param>
    /// <returns>命中且源文件未变化时返回真</returns>
    public bool TryGet(string key, DateTimeOffset lastModified, long length, out byte[]? content)
    {
        lock (_sync)
        {
            if (!_entries.TryGetValue(key, out var node))
            {
                content = null;
                return false;
            }

            if (node.Value.LastModified != lastModified || node.Value.Length != length)
            {
                _entries.Remove(key);
                _lru.Remove(node);
                _bytes -= node.Value.Content.Length;
                content = null;
                return false;
            }

            _lru.Remove(node);
            _lru.AddFirst(node);
            content = node.Value.Content;
            return true;
        }
    }

    /// <summary>
    /// 写入缓存条目
    /// </summary>
    /// <param name="key">缓存键</param>
    /// <param name="lastModified">源文件最后修改时间</param>
    /// <param name="length">源文件长度</param>
    /// <param name="content">缓存内容</param>
    public void Set(string key, DateTimeOffset lastModified, long length, byte[] content)
    {
        lock (_sync)
        {
            if (_entries.Remove(key, out var existing))
            {
                _lru.Remove(existing);
                _bytes -= existing.Value.Content.Length;
            }

            if (content.Length > _maxBytes)
            {
                return;
            }

            while ((_bytes + content.Length > _maxBytes || _entries.Count >= MaxEntries) && _lru.Last is { } tail)
            {
                _entries.Remove(tail.Value.Key);
                _lru.RemoveLast();
                _bytes -= tail.Value.Content.Length;
            }

            var node = _lru.AddFirst(new Entry(key, lastModified, length, content));
            _entries[key] = node;
            _bytes += content.Length;
        }
    }

    /// <summary>
    /// 按插件标识清除缓存条目
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public void EvictPlugin(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        lock (_sync)
        {
            var node = _lru.First;
            while (node is not null)
            {
                var next = node.Next;
                if (string.Equals(FurionPluginPaths.FirstSegment(node.Value.Key), pluginId, StringComparison.Ordinal))
                {
                    _entries.Remove(node.Value.Key);
                    _lru.Remove(node);
                    _bytes -= node.Value.Content.Length;
                }

                node = next;
            }
        }
    }

    /// <summary>
    /// 一条缓存内容
    /// </summary>
    /// <param name="Key">缓存键</param>
    /// <param name="LastModified">源文件最后修改时间</param>
    /// <param name="Length">源文件长度</param>
    /// <param name="Content">缓存内容</param>
    private sealed record Entry(string Key, DateTimeOffset LastModified, long Length, byte[] Content);
}
