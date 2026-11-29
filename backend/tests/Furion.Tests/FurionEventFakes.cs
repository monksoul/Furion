// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections.Concurrent;

namespace Furion.Tests;

/// <summary>
/// 测试用可设定时钟
/// </summary>
/// <remarks>
/// GetUtcNow 返回可写的 Now 属性，测试直接改 Now 或调用 Advance 推进。
/// 供事件测试断言订阅时间戳与超时行为。
/// </remarks>
/// <param name="now">初始当前时间</param>
internal sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
{
    /// <summary>
    /// 当前时间
    /// </summary>
    public DateTimeOffset Now { get; set; } = now;

    /// <inheritdoc />
    public override DateTimeOffset GetUtcNow() => Now;

    /// <summary>
    /// 推进时钟
    /// </summary>
    /// <param name="delta">推进时长</param>
    public void Advance(TimeSpan delta) => Now += delta;
}

/// <summary>
/// 测试用事件收件箱
/// </summary>
/// <remarks>
/// 订阅回调把收到的负载入队，WaitForAsync 限时等到指定数量到齐。
/// 断言广播与定向投递只到目标订阅者。
/// </remarks>
/// <typeparam name="T">事件类型</typeparam>
internal sealed class EventInbox<T>
{
    /// <summary>
    /// 收到的负载
    /// </summary>
    private readonly ConcurrentQueue<T> _items = new();

    /// <summary>
    /// 到达信号
    /// </summary>
    private readonly SemaphoreSlim _signal = new(0);

    /// <summary>
    /// 收到的事件数
    /// </summary>
    public int Count => _items.Count;

    /// <summary>
    /// 收到的负载清单
    /// </summary>
    public IReadOnlyList<T> Items => [.. _items];

    /// <summary>
    /// 记录到达
    /// </summary>
    /// <param name="item">事件负载</param>
    public void Add(T item)
    {
        _items.Enqueue(item);
        _signal.Release();
    }

    /// <summary>
    /// 限时等到数量到齐
    /// </summary>
    /// <remarks>
    /// 每次等待上限 10 秒，到点仍未凑齐就返回 false。
    /// </remarks>
    /// <param name="count">期望数量</param>
    /// <returns>是否在期限内到达</returns>
    public async Task<bool> WaitForAsync(int count)
    {
        while (_items.Count < count)
        {
            if (!await _signal.WaitAsync(TimeSpan.FromSeconds(10)))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>
/// 事件测试的最小装配上下文
/// </summary>
/// <remarks>
/// 一次组装即时发布订阅事件总线、可推进时钟、租户上下文与默认选项。
/// 租户是一套插件配置与数据的隔离单位，不同租户互不可见。
/// 大脑是随宿主运行的纯插件运行时，本上下文只覆盖它保留的即时事件，不含定时与持久化。
/// Dispose 为空操作，测试结束无需清理。
/// </remarks>
internal sealed class EventTestContext : IDisposable
{
    /// <summary>
    /// 初始化事件测试上下文
    /// </summary>
    /// <param name="now">初始当前时间，为空时取 2026-01-01 零点</param>
    /// <param name="options">事件总线选项，为空时取缺省选项</param>
    public EventTestContext(DateTimeOffset? now = null, FurionEventOptions? options = null)
    {
        Clock = new MutableTimeProvider(now ?? new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        Options = options ?? new FurionEventOptions();
        Tenant = new FurionTenant();
        Bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance, Tenant, Options, Clock);
    }

    /// <summary>
    /// 时钟
    /// </summary>
    public MutableTimeProvider Clock { get; }

    /// <summary>
    /// 事件总线选项
    /// </summary>
    public FurionEventOptions Options { get; }

    /// <summary>
    /// 租户上下文
    /// </summary>
    public FurionTenant Tenant { get; }

    /// <summary>
    /// 事件总线
    /// </summary>
    public FurionEventBus Bus { get; }

    /// <summary>
    /// 释放测试上下文
    /// </summary>
    /// <remarks>
    /// 释放为空操作。
    /// </remarks>
    public void Dispose()
    {
    }
}
