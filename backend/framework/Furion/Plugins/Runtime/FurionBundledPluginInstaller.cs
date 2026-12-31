// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Plugins.Runtime;

/// <summary>
/// 随宿主分发插件安装器
/// </summary>
/// <remarks>
/// 宿主启动时安装分发包里的插件。
/// 已装过的包跳过，单个包失败只记日志并继续装下一个，取消时停止。
/// 按分发通道信任安装，严格信任档下未签名或不受信签名仍可装。
/// </remarks>
internal sealed class FurionBundledPluginInstaller : IHostedService
{
    /// <summary>
    /// 包目录
    /// </summary>
    private readonly string _directory;

    /// <summary>
    /// 插件注册中心
    /// </summary>
    private readonly IFurionPluginRegistry _registry;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionBundledPluginInstaller> _logger;

    /// <summary>
    /// 初始化安装器
    /// </summary>
    /// <param name="directory">包目录</param>
    /// <param name="registry">插件注册中心</param>
    /// <param name="logger">日志记录器</param>
    /// <exception cref="ArgumentNullException">目录、注册中心或日志记录器为空时抛出</exception>
    /// <exception cref="ArgumentException">目录为空或只含空白时抛出</exception>
    public FurionBundledPluginInstaller(string directory, IFurionPluginRegistry registry,
        ILogger<FurionBundledPluginInstaller> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(logger);
        _directory = directory;
        _registry = registry;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        if (!Directory.Exists(_directory))
        {
            return;
        }

        var packages = Directory.EnumerateFiles(_directory, "*" + FurionDefaults.PluginPackageExtension)
            .OrderBy(static path => path, StringComparer.Ordinal)
            .ToList();
        foreach (var packagePath in packages)
        {
            try
            {
                await using var package = File.OpenRead(packagePath);
                var installed = await _registry.TryInstallBundledAsync(package, cancellationToken);
                _logger.LogInformation(
                    installed
                        ? "Bundled plugin package install completed: {Package}"
                        : "Bundled plugin package covered by a developer plugin source; skipped: {Package}",
                    Path.GetFileName(packagePath));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (FurionPluginAlreadyInstalledException)
            {
                _logger.LogDebug("Bundled plugin package already installed: {Package}", Path.GetFileName(packagePath));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Bundled plugin package rejected: {Package}", Path.GetFileName(packagePath));
            }
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
