// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.PlatformModules;
using Furion.Plugins.Registry;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Furion.Plugins.Runtime;

/// <summary>
/// 启动横幅宿主服务，打印框架版本和插件数量
/// </summary>
/// <remarks>
/// 插件数量含开发模式插件。
/// 失败插件逐条输出失败摘要与修复建议。
/// 关闭启动横幅开关后不输出。
/// </remarks>
internal sealed class FurionStartupBannerHost : IHostedService
{
    /// <summary>
    /// 插件注册中心
    /// </summary>
    private readonly IFurionPluginRegistry _registry;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionStartupBannerHost> _logger;

    /// <summary>
    /// 宿主环境
    /// </summary>
    private readonly IHostEnvironment _environment;

    /// <summary>
    /// 大脑配置
    /// </summary>
    private readonly FurionOptions _options;

    /// <summary>
    /// 启动横幅计时状态
    /// </summary>
    private readonly FurionStartupBannerState _state;

    /// <summary>
    /// 启动通知收集器
    /// </summary>
    private readonly FurionStartupNoticeCollector _notices;

    /// <summary>
    /// 启动期已观测到的安全事实
    /// </summary>
    private readonly FurionProductionSafetyFacts _facts;

    /// <summary>
    /// 宿主服务容器
    /// </summary>
    private readonly IServiceProvider? _services;

    /// <summary>
    /// 宿主服务器，为空时不打印监听地址
    /// </summary>
    private readonly IServer? _server;

    /// <summary>
    /// 宿主生命周期，应用启动完成后输出横幅
    /// </summary>
    private readonly IHostApplicationLifetime _lifetime;

    /// <summary>
    /// 横幅是否已输出
    /// </summary>
    private int _printed;

    /// <summary>
    /// 初始化启动横幅宿主服务
    /// </summary>
    /// <param name="registry">插件注册中心</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="options">大脑配置</param>
    /// <param name="state">启动横幅计时状态</param>
    /// <param name="facts">启动期已观测到的安全事实</param>
    /// <param name="lifetime">宿主生命周期，应用启动完成后才输出横幅</param>
    /// <param name="server">宿主服务器，默认空，为空时不打印监听地址</param>
    /// <param name="notices">启动通知收集器，默认空，为空时使用空收集器</param>
    /// <param name="services">宿主服务容器，默认空，为空时不声明认证口径</param>
    /// <exception cref="ArgumentNullException">任一非可选依赖为空时抛出</exception>
    public FurionStartupBannerHost(IFurionPluginRegistry registry, ILogger<FurionStartupBannerHost> logger, IHostEnvironment environment, FurionOptions options, FurionStartupBannerState state,
        FurionProductionSafetyFacts facts, IHostApplicationLifetime lifetime, IServer? server = null, FurionStartupNoticeCollector? notices = null, IServiceProvider? services = null)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(lifetime);
        _registry = registry;
        _logger = logger;
        _environment = environment;
        _options = options;
        _state = state;
        _facts = facts;
        _notices = notices ?? new FurionStartupNoticeCollector();
        _services = services;
        _lifetime = lifetime;
        _server = server;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_options.Observability.StartupBanner)
        {
            return Task.CompletedTask;
        }

        _lifetime.ApplicationStarted.Register(static state => ((FurionStartupBannerHost)state!).PrintBanner(), this);
        return Task.CompletedTask;
    }

    /// <summary>
    /// 输出横幅
    /// </summary>
    private void PrintBanner()
    {
        if (Interlocked.Exchange(ref _printed, 1) == 1)
        {
            return;
        }

        var informationalVersion = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
        var version = informationalVersion.Split('+')[0];
        var records = _registry.Running;
        var activatedCount = records.Count(static record => record.State is FurionPluginState.Enabled);
        var failedCount = records.Count(static record => record.State is FurionPluginState.Failed);
        var restartCount = _registry.PendingRestarts.Count;
        var listen = ResolveListenAddress();
        var root = ResolveRootAddress(listen);
        var console = ResolveConsoleAddress(listen);
        var auth = ResolveAuthenticationMode();
        var keys = ResolveKeyMode();
        _logger.LogInformation(
            "Furion {Version} ready\n      runtime      {Runtime}\n      environment  {Environment}\n      auth         {Auth}\n      keys         {Keys}\n      listen       {Listen}\n      root         {Root}\n      console      {Console}\n      route        {RoutePrefix}\n      plugins      {ActivatedCount} activated, {FailedCount} failed, {TotalCount} installed\n      pending      {RestartCount} plugin(s) need a host restart to release residue\n      startup      {StartupMilliseconds:0.0} ms{NoticeLines}",
            version, RuntimeInformation.FrameworkDescription, _environment.EnvironmentName, auth, keys, listen, root, console, _options.RoutePrefix, activatedCount, failedCount, records.Count, restartCount, _state.Elapsed.TotalMilliseconds, FormatNoticeLines());

        foreach (var record in records)
        {
            if (record.State is FurionPluginState.Failed)
            {
                _logger.LogError(
                    "plugin       {PluginId} {Version} failed to activate\n      failure      {Failure}\n      remedy       fix the reported cause, then reload the plugin from the admin console or restart the host",
                    record.PluginId,
                    record.Manifest.Version,
                    record.Failure ?? "unknown");
            }
            else if (record.State is FurionPluginState.Enabled && _logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug(
                    "plugin       {PluginId} {Version} activated from {InstallPath}",
                    record.PluginId,
                    record.Manifest.Version,
                    record.InstallPath);
            }
        }
    }

    /// <summary>
    /// 解析当前认证口径
    /// </summary>
    /// <remarks>
    /// 横幅只声明是否注册了认证守门契约。
    /// </remarks>
    /// <returns>认证口径文本</returns>
    private string ResolveAuthenticationMode()
    {
        if (_services is null)
        {
            return "none (no authentication provider registered)";
        }

        if (_services.GetService(typeof(FurionDynamicServiceRegistry)) is FurionDynamicServiceRegistry dynamicServices
            && dynamicServices.GetOwners(typeof(IFurionAuthenticationGate)) is { Length: > 0 })
        {
            return "plugin gate (FurionBearer)";
        }

        return _services.GetService(typeof(IFurionAuthenticationGate)) is null
            ? "none (no authentication provider registered)"
            : "plugin gate (FurionBearer)";
    }

    /// <summary>
    /// 解析密钥口径
    /// </summary>
    /// <remarks>
    /// 任一密钥环退化成进程内临时密钥时，横幅必须写明，重启后旧数据无法解密。
    /// </remarks>
    /// <returns>密钥口径文本</returns>
    private string ResolveKeyMode()
    {
        return _facts.ConfigurationKeysEphemeral || _facts.ExternalLoginKeysEphemeral
            ? "in-process (temporary, lost on restart)"
            : "persisted key ring";
    }

    /// <summary>
    /// 格式化插件提供的启动通知
    /// </summary>
    /// <remarks>
    /// 没有通知时返回空串。
    /// </remarks>
    /// <returns>以换行开头的通知行文本</returns>
    private string FormatNoticeLines()
    {
        var notices = _notices.Snapshot();
        if (notices.Length == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        foreach (var (pluginId, text) in notices)
        {
            _ = builder.Append('\n').Append("      notice       [").Append(pluginId).Append("] ").Append(text);
        }

        return builder.ToString();
    }

    /// <summary>
    /// 取宿主实际监听的第一个地址
    /// </summary>
    /// <remarks>
    /// 服务器尚未启动或没有地址特性时返回空串。
    /// </remarks>
    /// <returns>监听地址</returns>
    private string ResolveListenAddress()
    {
        var addresses = _server?.Features.Get<IServerAddressesFeature>()?.Addresses;
        return addresses is { Count: > 0 } ? addresses.First() : string.Empty;
    }

    /// <summary>
    /// 取根前端地址
    /// </summary>
    /// <remarks>
    /// 没有插件占用时显示未挂载。
    /// </remarks>
    /// <param name="listen">监听地址</param>
    /// <returns>根前端地址或未挂载说明</returns>
    private string ResolveRootAddress(string listen)
    {
        if (_registry.FindActiveRootMount() is null)
        {
            return "not mounted";
        }

        return string.IsNullOrEmpty(listen)
            ? string.Empty
            : listen.TrimEnd('/') + "/";
    }

    /// <summary>
    /// 取管理控制台地址
    /// </summary>
    /// <remarks>
    /// 没有插件占用时显示未挂载。
    /// </remarks>
    /// <param name="listen">监听地址</param>
    /// <returns>管理控制台地址或未挂载说明</returns>
    private string ResolveConsoleAddress(string listen)
    {
        if (_registry.FindActiveAdminMount() is null)
        {
            return "not mounted";
        }

        return string.IsNullOrEmpty(listen)
            ? string.Empty
            : listen.TrimEnd('/') + _options.RoutePrefix.TrimEnd('/') + "/";
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
