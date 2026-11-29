// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Development;

/// <summary>
/// 开发模式插件解析宿主服务
/// </summary>
/// <remarks>
/// 启动时解析一次，目录清单写进 <see cref="FurionPluginHostOptions.DeveloperPaths" />。
/// 没有开发模式来源时写空清单，安装目录和随宿主分发目录照常生效。
/// </remarks>
internal sealed class FurionDeveloperPluginResolutionHost : IHostedService
{
    /// <summary>
    /// 大脑配置
    /// </summary>
    private readonly FurionOptions _options;

    /// <summary>
    /// 宿主环境
    /// </summary>
    private readonly IHostEnvironment _environment;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionDeveloperPluginResolver> _logger;

    /// <summary>
    /// 开发模式插件解析结果缓存
    /// </summary>
    private readonly FurionDeveloperPluginResolutionCache _cache;

    /// <summary>
    /// 初始化开发模式插件解析宿主服务
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="cache">开发模式插件解析结果缓存</param>
    /// <exception cref="ArgumentNullException">配置、宿主环境、日志记录器或缓存为空时抛出</exception>
    public FurionDeveloperPluginResolutionHost(FurionOptions options, IHostEnvironment environment, ILogger<FurionDeveloperPluginResolver> logger, FurionDeveloperPluginResolutionCache cache)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(cache);
        _options = options;
        _environment = environment;
        _logger = logger;
        _cache = cache;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var resolution = _cache.GetOrResolve(() => new FurionDeveloperPluginResolver(_options, _environment, _logger).Resolve());
        _options.PluginHost.ReplaceDeveloperPaths(resolution.Directories);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
