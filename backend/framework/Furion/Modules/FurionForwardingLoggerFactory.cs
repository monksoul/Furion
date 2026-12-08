// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 装配期日志工厂转发器
/// </summary>
/// <remarks>
/// 装配期日志写入后备工厂。
/// 宿主工厂可用后写入宿主工厂。
/// </remarks>
/// <param name="fallbackFactory">创建后备日志工厂的委托，首次取日志工厂时调用</param>
internal sealed class FurionForwardingLoggerFactory(Func<ILoggerFactory> fallbackFactory) : ILoggerFactory
{
    /// <summary>
    /// 转发目标
    /// </summary>
    private ILoggerFactory? _target;

    /// <summary>
    /// 后备日志工厂，首次使用时创建
    /// </summary>
    private ILoggerFactory? _fallback;

    /// <summary>
    /// 后备工厂创建锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 换用宿主日志工厂
    /// </summary>
    /// <param name="factory">宿主日志工厂</param>
    public void Attach(ILoggerFactory factory) => Volatile.Write(ref _target, factory);

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => Resolve().CreateLogger(categoryName);

    /// <inheritdoc />
    public void AddProvider(ILoggerProvider provider) => Resolve().AddProvider(provider);

    /// <inheritdoc />
    /// <remarks>
    /// 不释放已转发的日志工厂。
    /// </remarks>
    public void Dispose()
    {
    }

    /// <summary>
    /// 取当前日志工厂
    /// </summary>
    /// <returns>宿主日志工厂或后备日志工厂</returns>
    private ILoggerFactory Resolve()
    {
        if (Volatile.Read(ref _target) is { } target)
        {
            return target;
        }

        lock (_sync)
        {
            return Volatile.Read(ref _target) ?? (_fallback ??= fallbackFactory());
        }
    }
}
