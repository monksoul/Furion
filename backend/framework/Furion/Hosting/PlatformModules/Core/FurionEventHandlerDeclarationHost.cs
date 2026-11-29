// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 启动阶段异步登记插件事件处理器发现声明
/// </summary>
/// <remarks>
/// 先于插件启动宿主启动，插件激活时事件处理器已订阅。
/// 登记失败按启动失败处理，异常抛回宿主启动管线。
/// </remarks>
internal sealed class FurionEventHandlerDeclarationHost : IHostedService
{
    /// <summary>
    /// 创建事件处理器发现声明
    /// </summary>
    private readonly Func<FurionDiscoveryDeclaration> _createDeclaration;

    /// <summary>
    /// 登记发现声明
    /// </summary>
    private readonly Func<FurionDiscoveryDeclaration, Task> _declare;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// 初始化事件处理器声明宿主服务
    /// </summary>
    /// <param name="createDeclaration">创建发现声明</param>
    /// <param name="declare">登记发现声明</param>
    /// <param name="loggerFactory">日志工厂</param>
    /// <exception cref="ArgumentNullException">任一参数为空时抛出</exception>
    public FurionEventHandlerDeclarationHost(
        Func<FurionDiscoveryDeclaration> createDeclaration,
        Func<FurionDiscoveryDeclaration, Task> declare,
        ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(createDeclaration);
        ArgumentNullException.ThrowIfNull(declare);
        ArgumentNullException.ThrowIfNull(loggerFactory);

        _createDeclaration = createDeclaration;
        _declare = declare;
        _logger = loggerFactory.CreateLogger(nameof(FurionPluginDeclarationBinder));
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _declare(_createDeclaration()).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Registering the plugin event-handler discovery declaration failed; host startup stops.");
            throw;
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
