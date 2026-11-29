// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime.ExternalProcess;

/// <summary>
/// 进程型插件输出日志转发器
/// </summary>
/// <remarks>
/// 按子进程类别和事件号写入宿主日志，无法识别的输出原样转发不丢弃。
/// 多行日志按空闲间隔聚合成一条，超过行数或字符数上限另起一条。
/// </remarks>
internal sealed class FurionExternalProcessLogForwarder : IDisposable
{
    /// <summary>
    /// 子进程日志空闲聚合时长
    /// </summary>
    private static readonly TimeSpan s_idleFlushDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// 单条聚合日志的行数上限
    /// </summary>
    private const int MaxPendingLines = 256;

    /// <summary>
    /// 单条聚合日志的字符数上限
    /// </summary>
    private const int MaxPendingChars = 64 * 1024;

    /// <summary>
    /// 类别到记录器缓存的上限
    /// </summary>
    private const int MaxCachedLoggers = 64;

    /// <summary>
    /// 日志类别前缀
    /// </summary>
    private const string CategoryPrefix = "Furion.ExternalPlugin.";

    /// <summary>
    /// 普通输出类别后缀
    /// </summary>
    private const string OutputCategorySuffix = ".Output";

    /// <summary>
    /// 标准错误类别后缀
    /// </summary>
    private const string ErrorCategorySuffix = ".Stderr";

    /// <summary>
    /// 插件标识
    /// </summary>
    private readonly string _pluginId;

    /// <summary>
    /// 日志记录器工厂
    /// </summary>
    private readonly ILoggerFactory _loggerFactory;

    /// <summary>
    /// 空闲刷新计时器
    /// </summary>
    private readonly ITimer _flushTimer;

    /// <summary>
    /// 日志类别到记录器的缓存
    /// </summary>
    private readonly Dictionary<string, ILogger> _loggers = new(StringComparer.Ordinal);

    /// <summary>
    /// 输出缓冲互斥锁
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// 标准输出待聚合日志
    /// </summary>
    private PendingEntry? _stdoutPending;

    /// <summary>
    /// 标准错误待聚合日志
    /// </summary>
    private PendingEntry? _stderrPending;

    /// <summary>
    /// 是否已释放
    /// </summary>
    private bool _disposed;

    /// <summary>
    /// 初始化输出日志转发器
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="loggerFactory">日志记录器工厂</param>
    /// <param name="timeProvider">时间提供器</param>
    /// <exception cref="ArgumentNullException">插件标识、日志记录器工厂或时间提供器为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public FurionExternalProcessLogForwarder(string pluginId, ILoggerFactory loggerFactory, TimeProvider timeProvider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(loggerFactory);
        ArgumentNullException.ThrowIfNull(timeProvider);
        _pluginId = pluginId;
        _loggerFactory = loggerFactory;
        _flushTimer = timeProvider.CreateTimer(static state => ((FurionExternalProcessLogForwarder)state!).Flush(), this, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// 写入一行子进程输出
    /// </summary>
    /// <param name="line">输出行，空时忽略</param>
    /// <param name="isError">是否来自标准错误流</param>
    public void Write(string? line, bool isError)
    {
        if (line is null)
        {
            return;
        }

        line = Sanitize(line);
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            var pending = isError ? _stderrPending : _stdoutPending;
            if (TryParseHeader(line, out var level, out var category, out var eventId))
            {
                FlushPending(isError);
                pending = new PendingEntry(_pluginId, level, category, eventId);
                if (isError)
                {
                    _stderrPending = pending;
                }
                else
                {
                    _stdoutPending = pending;
                }
            }
            else if (pending is not null && IsContinuation(line))
            {
                if (!pending.TryAppend(line))
                {
                    RotateAndContinue(isError, line);
                }
            }
            else
            {
                FlushPending(isError);
                WritePlain(line, isError);
            }

            _flushTimer.Change(s_idleFlushDelay, Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>
    /// 刷新两个流的待聚合日志
    /// </summary>
    public void Flush()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            FlushPending(isError: false);
            FlushPending(isError: true);
            _flushTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            FlushPending(isError: false);
            FlushPending(isError: true);
            _disposed = true;
            _flushTimer.Dispose();
        }
    }

    /// <summary>
    /// 达到上限时另起一条并沿用日志头
    /// </summary>
    /// <param name="isError">是否标准错误流</param>
    /// <param name="line">触发分段的续行</param>
    private void RotateAndContinue(bool isError, string line)
    {
        var previous = isError ? _stderrPending : _stdoutPending;
        FlushPending(isError);
        if (previous is null)
        {
            return;
        }

        var next = new PendingEntry(_pluginId, previous.Level, previous.SourceCategory, previous.EventId);
        next.TryAppend(line);
        if (isError)
        {
            _stderrPending = next;
        }
        else
        {
            _stdoutPending = next;
        }
    }

    /// <summary>
    /// 刷新指定流的待聚合日志
    /// </summary>
    /// <param name="isError">是否标准错误流</param>
    private void FlushPending(bool isError)
    {
        var pending = isError ? _stderrPending : _stdoutPending;
        if (pending is null)
        {
            return;
        }

        if (isError)
        {
            _stderrPending = null;
        }
        else
        {
            _stdoutPending = null;
        }

        var logger = GetLogger(pending.Category);
        logger.Log(pending.Level, new EventId(pending.EventId), pending.Message, null, static (state, _) => state);
    }

    /// <summary>
    /// 写入无法识别的输出行
    /// </summary>
    /// <remarks>
    /// 标准错误行按警告记录，标准输出行按信息记录。
    /// </remarks>
    /// <param name="line">输出行</param>
    /// <param name="isError">是否标准错误流</param>
    private void WritePlain(string line, bool isError)
    {
        var category = CategoryPrefix + _pluginId + (isError ? ErrorCategorySuffix : OutputCategorySuffix);
        var logger = GetLogger(category);
        if (isError)
        {
            logger.LogWarning("{Output}", line);
        }
        else
        {
            logger.LogInformation("{Output}", line);
        }
    }

    /// <summary>
    /// 按类别取得记录器
    /// </summary>
    /// <param name="category">日志类别</param>
    /// <returns>日志记录器</returns>
    private ILogger GetLogger(string category)
    {
        if (_loggers.TryGetValue(category, out var logger))
        {
            return logger;
        }

        if (_loggers.Count >= MaxCachedLoggers)
        {
            _loggers.Clear();
        }

        logger = _loggerFactory.CreateLogger(category);
        _loggers[category] = logger;
        return logger;
    }

    /// <summary>
    /// 清洗子进程输出里的控制字符
    /// </summary>
    /// <remarks>
    /// 控制字符替换为空格，制表符保留。
    /// </remarks>
    /// <param name="line">原始输出行</param>
    /// <returns>清洗后的输出行</returns>
    private static string Sanitize(string line)
    {
        var hasControl = false;
        foreach (var character in line)
        {
            if (character != '\t' && char.IsControl(character))
            {
                hasControl = true;
                break;
            }
        }

        if (!hasControl)
        {
            return line;
        }

        var builder = new StringBuilder(line.Length);
        foreach (var character in line)
        {
            builder.Append(character == '\t' || !char.IsControl(character) ? character : ' ');
        }

        return builder.ToString();
    }

    /// <summary>
    /// 判断是否为标准控制台日志头
    /// </summary>
    /// <param name="line">输出行</param>
    /// <param name="level">解析出的日志级别</param>
    /// <param name="category">解析出的子进程类别</param>
    /// <param name="eventId">解析出的事件号</param>
    /// <returns>是日志头返回真</returns>
    private static bool TryParseHeader(string line, out LogLevel level, out string category, out int eventId)
    {
        level = LogLevel.None;
        category = string.Empty;
        eventId = 0;

        var separator = line.IndexOf(": ", StringComparison.Ordinal);
        if (separator <= 0)
        {
            return false;
        }

        level = line[..separator] switch
        {
            "trce" => LogLevel.Trace,
            "dbug" => LogLevel.Debug,
            "info" => LogLevel.Information,
            "warn" => LogLevel.Warning,
            "fail" => LogLevel.Error,
            "crit" => LogLevel.Critical,
            _ => LogLevel.None
        };
        if (level == LogLevel.None)
        {
            return false;
        }

        var rest = line[(separator + 2)..];
        var eventStart = rest.LastIndexOf('[');
        if (eventStart <= 0 || rest[^1] != ']' || !int.TryParse(rest[(eventStart + 1)..^1], out eventId))
        {
            return false;
        }

        category = rest[..eventStart];
        return category.Length > 0;
    }

    /// <summary>
    /// 判断是否为续行
    /// </summary>
    /// <param name="line">输出行</param>
    /// <returns>空行或首个字符为空白时返回真</returns>
    private static bool IsContinuation(string line) => line.Length == 0 || char.IsWhiteSpace(line[0]);

    /// <summary>
    /// 待聚合的子进程日志
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="level">日志级别</param>
    /// <param name="category">子进程类别</param>
    /// <param name="eventId">事件号</param>
    private sealed class PendingEntry(string pluginId, LogLevel level, string category, int eventId)
    {
        /// <summary>
        /// 日志正文缩进宽度
        /// </summary>
        private int? _indent;

        /// <summary>
        /// 已累计的字符数
        /// </summary>
        private int _chars;

        /// <summary>
        /// 子进程原始类别
        /// </summary>
        public string SourceCategory { get; } = category;

        /// <summary>
        /// 日志级别
        /// </summary>
        public LogLevel Level { get; } = level;

        /// <summary>
        /// 宿主日志类别
        /// </summary>
        public string Category { get; } = CategoryPrefix + pluginId + "." + category;

        /// <summary>
        /// 事件号
        /// </summary>
        public int EventId { get; } = eventId;

        /// <summary>
        /// 日志正文行
        /// </summary>
        private List<string> Lines { get; } = [];

        /// <summary>
        /// 聚合后的日志正文
        /// </summary>
        public string Message => string.Join(Environment.NewLine, Lines);

        /// <summary>
        /// 追加正文行并统一去掉控制台日志缩进
        /// </summary>
        /// <param name="line">输出行</param>
        /// <returns>追加成功返回真，达到上限返回假</returns>
        public bool TryAppend(string line)
        {
            if (Lines.Count >= MaxPendingLines || _chars + line.Length > MaxPendingChars)
            {
                return false;
            }

            if (line.Length == 0)
            {
                Lines.Add(string.Empty);
                return true;
            }

            var indent = 0;
            while (indent < line.Length && char.IsWhiteSpace(line[indent]))
            {
                indent++;
            }

            _indent ??= indent;
            var stripped = line.Length >= _indent.Value ? line[_indent.Value..] : line.TrimStart();
            Lines.Add(stripped);
            _chars += stripped.Length;
            return true;
        }
    }
}
