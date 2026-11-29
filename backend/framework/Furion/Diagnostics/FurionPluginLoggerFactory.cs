// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 给插件日志类别加插件归属前缀的日志工厂
/// </summary>
/// <remarks>
/// 插件容器未自带 <see cref="ILoggerFactory" /> 时注册本实现。
/// 已带插件前缀的类别不再重复加。
/// </remarks>
/// <param name="pluginId">插件标识</param>
/// <param name="inner">宿主日志工厂</param>
/// <exception cref="ArgumentNullException">宿主日志工厂为空时抛出</exception>
/// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
internal sealed class FurionPluginLoggerFactory(string pluginId, ILoggerFactory inner) : ILoggerFactory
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
    private readonly ILoggerFactory _inner = inner ?? throw new ArgumentNullException(nameof(inner));

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName)
        => _inner.CreateLogger(categoryName.StartsWith(FurionLogCategories.PluginPrefix, StringComparison.Ordinal)
            ? categoryName
            : string.Concat(FurionLogCategories.ForPlugin(_pluginId), ".", categoryName));

    /// <inheritdoc />
    public void AddProvider(ILoggerProvider provider) => _inner.AddProvider(provider);

    /// <inheritdoc />
    public void Dispose()
    {
    }
}
