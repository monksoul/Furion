// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 给插件日志类别加插件归属前缀的日志工厂
/// </summary>
/// <remarks>
/// 没有插件前缀的日志类别自动添加归属前缀。
/// 插件提供器只登记在本工厂，本对象释放时一并释放。
/// </remarks>
internal sealed class FurionPluginLoggerFactory : ILoggerFactory, IDisposable
{
    /// <summary>
    /// 插件标识
    /// </summary>
    private readonly string _pluginId;

    /// <summary>
    /// 宿主日志工厂
    /// </summary>
    private readonly ILoggerFactory _factory;

    /// <summary>
    /// 初始化插件日志工厂
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="inner">宿主日志工厂</param>
    /// <exception cref="ArgumentNullException">插件标识或宿主日志工厂为 null 时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public FurionPluginLoggerFactory(string pluginId, ILoggerFactory inner)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(inner);
        _pluginId = pluginId;
        _factory = LoggerFactory.Create(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Trace);
            builder.AddProvider(new FurionPluginHostLoggerProvider(_pluginId, inner));
        });
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => _factory.CreateLogger(
        categoryName.StartsWith(FurionLogCategories.PluginPrefix, StringComparison.Ordinal)
            ? categoryName
            : string.Concat(FurionLogCategories.ForPlugin(_pluginId), ".", categoryName));

    /// <inheritdoc />
    public void AddProvider(ILoggerProvider provider) => _factory.AddProvider(provider);

    /// <inheritdoc />
    public void Dispose() => _factory.Dispose();
}
