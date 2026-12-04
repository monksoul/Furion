// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 把插件本地日志转发到宿主日志管道的提供器
/// </summary>
/// <remarks>
/// 插件容器构建本地日志工厂时挂载本提供器。
/// 插件自己的提供器留在插件容器，宿主日志工厂不保存任何插件提供器。
/// 类别名已带插件类别前缀时原样转发，否则补插件类别前缀。
/// </remarks>
/// <param name="pluginId">插件标识</param>
/// <param name="hostFactory">宿主日志工厂</param>
/// <exception cref="ArgumentNullException">宿主日志工厂为空时抛出</exception>
/// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
internal sealed class FurionPluginHostLoggerProvider(string pluginId, ILoggerFactory hostFactory) : ILoggerProvider
{
    /// <summary>
    /// 插件标识
    /// </summary>
    private readonly string _pluginId = string.IsNullOrWhiteSpace(pluginId)
        ? throw new ArgumentException("The plugin id must not be empty.", nameof(pluginId))
        : pluginId;

    /// <summary>
    /// 宿主日志工厂
    /// </summary>
    private readonly ILoggerFactory _hostFactory = hostFactory ?? throw new ArgumentNullException(nameof(hostFactory));

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName)
        => new ForwardingLogger(_hostFactory.CreateLogger(categoryName.StartsWith(FurionLogCategories.PluginPrefix, StringComparison.Ordinal)
            ? categoryName
            : string.Concat(FurionLogCategories.ForPlugin(_pluginId), ".", categoryName)));

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <summary>
    /// 转发到宿主日志记录器的记录器
    /// </summary>
    /// <param name="inner">宿主日志记录器</param>
    private sealed class ForwardingLogger(ILogger inner) : ILogger
    {
        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => inner.BeginScope(state);

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => inner.IsEnabled(logLevel);

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => inner.Log(logLevel, eventId, state, exception, formatter);
    }
}
