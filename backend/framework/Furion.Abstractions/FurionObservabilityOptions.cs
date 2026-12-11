// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion;

/// <summary>
/// 观测分组选项
/// </summary>
/// <remarks>
/// 含事件与日志缓冲、日志采集与启动横幅。
/// 配置节 <c>Furion:Observability</c>。
/// </remarks>
public sealed class FurionObservabilityOptions
{
    /// <summary>
    /// 最近事件环形缓冲条数上限
    /// </summary>
    /// <remarks>
    /// 写满覆盖最旧，默认 10000。
    /// 配置键 <c>Furion:Observability:EventBufferMaxSize</c>。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public int EventBufferMaxSize
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = 10000;

    /// <summary>
    /// 最近日志环形缓冲条数上限
    /// </summary>
    /// <remarks>
    /// 写满覆盖最旧，默认 2000。
    /// 配置键 <c>Furion:Observability:LogBufferMaxSize</c>。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public int LogBufferMaxSize
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = 2000;

    /// <summary>
    /// 是否把宿主日志采集进最近日志缓冲
    /// </summary>
    /// <remarks>
    /// 为假时不采集宿主日志，默认真。
    /// 配置键 <c>Furion:Observability:LogCaptureEnabled</c>。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public bool LogCaptureEnabled
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = true;

    /// <summary>
    /// 日志采集的最低级别
    /// </summary>
    /// <remarks>
    /// 低于该级别的日志不进入最近日志缓冲，默认 <see cref="LogLevel.Trace" /> 即不过滤。
    /// 配置键 <c>Furion:Observability:LogCaptureMinimumLevel</c>。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public LogLevel LogCaptureMinimumLevel
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = LogLevel.Trace;

    /// <summary>
    /// 日志采集的类别前缀白名单，默认空
    /// </summary>
    /// <remarks>
    /// 只采集类别名以其中任一前缀开头的日志。
    /// 为空表示不过滤类别。
    /// 配置键 <c>Furion:Observability:LogCaptureCategoryPrefixes</c>。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public string[] LogCaptureCategoryPrefixes
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value is null ? value! : [.. value];
        }
    } = [];

    /// <summary>
    /// 是否把事件采集进最近事件缓冲
    /// </summary>
    /// <remarks>
    /// 为假时不采集新事件，默认真。
    /// 配置键 <c>Furion:Observability:EventCaptureEnabled</c>。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public bool EventCaptureEnabled
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = true;

    /// <summary>
    /// 是否输出启动横幅，默认真
    /// </summary>
    /// <remarks>
    /// 宿主启动后输出版本、地址与插件计数信息。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public bool StartupBanner
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = true;

    /// <summary>
    /// 是否已冻结
    /// </summary>
    private bool _frozen;

    /// <summary>
    /// 已冻结时拒绝修改
    /// </summary>
    /// <exception cref="NotSupportedException">校验后再次修改时抛出</exception>
    private void ThrowIfFrozen()
    {
        if (_frozen)
        {
            throw new NotSupportedException("Observability options are frozen after validation; change them only during host configuration.");
        }
    }

    /// <summary>
    /// 校验分组配置
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">事件缓冲小于 2、日志缓冲非正或采集级别为 <see cref="LogLevel.None" /> 时抛出</exception>
    /// <exception cref="ArgumentException">类别前缀含空白条目时抛出</exception>
    internal void Validate()
    {
        if (EventBufferMaxSize < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(EventBufferMaxSize), "EventBufferMaxSize must be at least 2.");
        }

        if (LogBufferMaxSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(LogBufferMaxSize), "LogBufferMaxSize must be positive.");
        }

        if (LogCaptureMinimumLevel == LogLevel.None)
        {
            throw new ArgumentOutOfRangeException(nameof(LogCaptureMinimumLevel), "LogCaptureMinimumLevel must not be None; disable LogCaptureEnabled instead.");
        }

        if (LogCaptureCategoryPrefixes is not null
            && LogCaptureCategoryPrefixes.Any(static prefix => string.IsNullOrWhiteSpace(prefix)))
        {
            throw new ArgumentException("LogCaptureCategoryPrefixes must not contain blank entries.", nameof(LogCaptureCategoryPrefixes));
        }

        _frozen = true;
    }

    /// <summary>
    /// 创建独立快照
    /// </summary>
    /// <returns>分组配置的副本</returns>
    internal FurionObservabilityOptions Snapshot()
    {
        var snapshot = (FurionObservabilityOptions)MemberwiseClone();
        var frozen = snapshot._frozen;
        snapshot._frozen = false;
        snapshot.LogCaptureCategoryPrefixes = LogCaptureCategoryPrefixes is null ? [] : [.. LogCaptureCategoryPrefixes];
        snapshot._frozen = frozen;
        return snapshot;
    }
}
