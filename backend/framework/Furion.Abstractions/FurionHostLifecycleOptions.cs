// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion;

/// <summary>
/// 宿主生命周期选项
/// </summary>
/// <remarks>
/// 含启动、准备、就绪信号与旧实例退出的等待预算。
/// 配置节 <c>Furion:HostLifecycle</c>。
/// </remarks>
public sealed class FurionHostLifecycleOptions
{
    /// <summary>
    /// 单个等待预算允许的最大值，10 分钟
    /// </summary>
    private static readonly TimeSpan s_maxTimeout = TimeSpan.FromMinutes(10);

    /// <summary>
    /// 是否已通过校验，1 表示已冻结
    /// </summary>
    private int _frozen;

    /// <summary>
    /// 新实例启动信号等待上限
    /// </summary>
    /// <remarks>
    /// 默认 30 秒，取值须大于 0 且不超过 10 分钟。
    /// 配置键 <c>Furion:HostLifecycle:LaunchTimeout</c>。
    /// </remarks>
    public TimeSpan LaunchTimeout
    {
        get => _launchTimeout;
        set
        {
            ThrowIfFrozen();
            _launchTimeout = value;
        }
    }

    /// <summary>
    /// 启动信号等待上限的存储字段
    /// </summary>
    private TimeSpan _launchTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 新实例准备信号等待上限
    /// </summary>
    /// <remarks>
    /// 默认 120 秒，取值须大于 0 且不超过 10 分钟。
    /// 配置键 <c>Furion:HostLifecycle:PreparedTimeout</c>。
    /// </remarks>
    public TimeSpan PreparedTimeout
    {
        get => _preparedTimeout;
        set
        {
            ThrowIfFrozen();
            _preparedTimeout = value;
        }
    }

    /// <summary>
    /// 准备信号等待上限的存储字段
    /// </summary>
    private TimeSpan _preparedTimeout = TimeSpan.FromSeconds(120);

    /// <summary>
    /// 新实例就绪信号等待上限
    /// </summary>
    /// <remarks>
    /// 默认 180 秒，取值须大于 0 且不超过 10 分钟。
    /// 配置键 <c>Furion:HostLifecycle:ReadinessTimeout</c>。
    /// </remarks>
    public TimeSpan ReadinessTimeout
    {
        get => _readinessTimeout;
        set
        {
            ThrowIfFrozen();
            _readinessTimeout = value;
        }
    }

    /// <summary>
    /// 就绪信号等待上限的存储字段
    /// </summary>
    private TimeSpan _readinessTimeout = TimeSpan.FromSeconds(180);

    /// <summary>
    /// 新实例等待旧实例退出的上限
    /// </summary>
    /// <remarks>
    /// 默认 120 秒，新进程会按插件停机上限抬高实际等待。
    /// 取值须大于 0 且不超过 10 分钟。
    /// 配置键 <c>Furion:HostLifecycle:ShutdownWaitTimeout</c>。
    /// </remarks>
    public TimeSpan ShutdownWaitTimeout
    {
        get => _shutdownWaitTimeout;
        set
        {
            ThrowIfFrozen();
            _shutdownWaitTimeout = value;
        }
    }

    /// <summary>
    /// 旧实例退出等待上限的存储字段
    /// </summary>
    private TimeSpan _shutdownWaitTimeout = TimeSpan.FromSeconds(120);

    /// <summary>
    /// 创建独立快照
    /// </summary>
    /// <returns>分组配置的副本</returns>
    internal FurionHostLifecycleOptions Snapshot() => new()
    {
        _launchTimeout = _launchTimeout,
        _preparedTimeout = _preparedTimeout,
        _readinessTimeout = _readinessTimeout,
        _shutdownWaitTimeout = _shutdownWaitTimeout
    };

    /// <summary>
    /// 校验分组配置
    /// </summary>
    /// <remarks>
    /// 校验通过后配置冻结，后续写入被拒绝。
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">任一超时不为正数或超过 10 分钟时抛出</exception>
    internal void Validate()
    {
        ValidateTimeout(LaunchTimeout, nameof(LaunchTimeout));
        ValidateTimeout(PreparedTimeout, nameof(PreparedTimeout));
        ValidateTimeout(ReadinessTimeout, nameof(ReadinessTimeout));
        ValidateTimeout(ShutdownWaitTimeout, nameof(ShutdownWaitTimeout));
        Volatile.Write(ref _frozen, 1);
    }

    /// <summary>
    /// 配置冻结后拒绝写入
    /// </summary>
    /// <exception cref="NotSupportedException">配置已通过校验时抛出</exception>
    private void ThrowIfFrozen()
    {
        if (Volatile.Read(ref _frozen) != 0)
        {
            throw new NotSupportedException("Host lifecycle options are frozen after validation; change them only during host configuration.");
        }
    }

    /// <summary>
    /// 校验单个等待预算
    /// </summary>
    /// <param name="value">等待预算</param>
    /// <param name="name">属性名</param>
    /// <exception cref="ArgumentOutOfRangeException">预算不为正数或超过上限时抛出</exception>
    private static void ValidateTimeout(TimeSpan value, string name)
    {
        if (value <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(name, $"{name} must be positive.");
        }

        if (value > s_maxTimeout)
        {
            throw new ArgumentOutOfRangeException(name, $"{name} must not exceed {s_maxTimeout.TotalMinutes:0} minutes.");
        }
    }
}
