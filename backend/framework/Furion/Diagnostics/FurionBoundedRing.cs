// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 固定容量的环形缓冲
/// </summary>
/// <remarks>
/// 追加到容量上限后覆盖最旧的一条。
/// 可以并发调用。
/// 容量小于 1 时按 1 处理。
/// </remarks>
/// <typeparam name="T">条目类型</typeparam>
/// <param name="capacity">容量</param>
/// <param name="onEvicted">覆盖最旧条目时触发的回调，默认空</param>
internal sealed class FurionBoundedRing<T>(int capacity, Action? onEvicted = null)
{
    /// <summary>
    /// 槽位
    /// </summary>
    private readonly T[] _slots = new T[Math.Max(1, capacity)];

    /// <summary>
    /// 同步锁
    /// </summary>
    private readonly Lock _lock = new();

    /// <summary>
    /// 当前写入位置
    /// </summary>
    private int _head;

    /// <summary>
    /// 已写入条数
    /// </summary>
    private int _count;

    /// <summary>
    /// 当前条目数
    /// </summary>
    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _count;
            }
        }
    }

    /// <summary>
    /// 追加条目，满则覆盖最旧
    /// </summary>
    /// <param name="item">条目</param>
    public void Add(T item)
    {
        bool evicted;
        lock (_lock)
        {
            evicted = _count >= _slots.Length;
            _slots[_head] = item;
            _head = (_head + 1) % _slots.Length;
            if (_count < _slots.Length)
            {
                _count++;
            }
        }

        if (evicted)
        {
            onEvicted?.Invoke();
        }
    }

    /// <summary>
    /// 按最新在前拷出全部条目
    /// </summary>
    /// <param name="sink">接收集合，条目追加到末尾</param>
    public void CopyTo(List<T> sink)
    {
        lock (_lock)
        {
            for (var offset = 0; offset < _count; offset++)
            {
                var index = _head - 1 - offset;
                if (index < 0)
                {
                    index += _slots.Length;
                }

                sink.Add(_slots[index]!);
            }
        }
    }
}
