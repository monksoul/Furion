// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.DataProtection;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 把统一认证入口端点挂到请求管道
/// </summary>
/// <remarks>
/// 端点为框架自有，随宿主常驻。
/// 认证方式按插件归属解析，插件卸载后解析不到实现。
/// 外部登录状态不复用宿主数据保护。
/// </remarks>
[FurionModule(After = [typeof(FurionEndpointDataSourcesModule), typeof(FurionProductionSafetyModule), typeof(FurionRoutingModule)], Before = [typeof(FurionPluginServiceScopeModule), typeof(FurionAuthenticationGateModule)])]
internal sealed class FurionAuthenticationEntryModule : IFurionModule
{
    /// <summary>
    /// 外部登录密钥环的应用名
    /// </summary>
    /// <remarks>
    /// 数据保护按应用名隔离，只供本模块使用。
    /// </remarks>
    private const string DataProtectionApplicationName = "Furion.ExternalLogin";

    /// <summary>
    /// 外部登录状态一次性记录容量
    /// </summary>
    /// <remarks>
    /// 状态记录与请求签名随机串使用独立记录池。
    /// </remarks>
    internal const int ExternalLoginStateNonceCapacity = 8_192;

    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        var keyDirectory = Path.Combine(context.Environment.ContentRootPath, context.Options.PluginHost.DataDirectory, "dp-keys");
        var protectionProvider = CreateStateProtectionProvider(
            keyDirectory,
            context.LoggerFactory.CreateLogger<FurionAuthenticationEntryModule>(),
            ResolveSafetyFacts(context.Services));

        context.Services.TryAddSingleton(serviceProvider => new FurionExternalLoginStateProtector(
            protectionProvider,
            CreateStateNonceStore(serviceProvider),
            serviceProvider.GetService<TimeProvider>(),
            ownsProtectionProvider: true));
        context.Services.TryAddSingleton(serviceProvider => new FurionExternalLoginExchangeStore(serviceProvider.GetService<TimeProvider>()));
    }

    /// <summary>
    /// 创建外部登录状态的一次性记录存储
    /// </summary>
    /// <remarks>
    /// 记录按提供者标识分区。
    /// </remarks>
    /// <param name="serviceProvider">当前宿主服务提供程序</param>
    /// <returns>一次性记录存储</returns>
    /// <exception cref="ArgumentNullException">服务提供程序为空时抛出</exception>
    private static FurionRequestNonceStore CreateStateNonceStore(IServiceProvider serviceProvider)
    {
        ArgumentNullException.ThrowIfNull(serviceProvider);
        return new FurionRequestNonceStore(
            serviceProvider.GetService<TimeProvider>(),
            serviceProvider.GetService<FurionOptions>(),
            maxEntries: ExternalLoginStateNonceCapacity);
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        var authPath = new PathString(FurionDefaults.AuthenticationPath(context.Options.RoutePrefix));
        context.App.UseWhen(
            httpContext => httpContext.Request.Path.StartsWithSegments(authPath),
            branch => branch.Use(static (httpContext, next) =>
            {
                FurionAuthenticationEntry.ApplyNoStore(httpContext);
                return next(httpContext);
            }));
        FurionAuthenticationEntry.Map(context.App);
    }

    /// <summary>
    /// 从当前宿主的服务集合取安全事实实例
    /// </summary>
    /// <remarks>
    /// 未登记时返回空。
    /// </remarks>
    /// <param name="services">当前宿主的服务集合</param>
    /// <returns>安全事实实例，未登记时为空</returns>
    private static FurionProductionSafetyFacts? ResolveSafetyFacts(IServiceCollection services)
    {
        foreach (var descriptor in services)
        {
            if (descriptor.ServiceType == typeof(FurionProductionSafetyFacts))
            {
                return descriptor.ImplementationInstance as FurionProductionSafetyFacts;
            }
        }

        return null;
    }

    /// <summary>
    /// 创建外部登录状态的数据保护提供程序
    /// </summary>
    /// <remarks>
    /// 重启后已签发的状态仍可解密。
    /// 目录不可写时退回进程内临时密钥，已签发状态重启后失效。
    /// 退回临时密钥后，非开发环境默认拒绝启动。
    /// </remarks>
    /// <param name="keyDirectory">密钥环目录</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="facts">安全事实容器，空时不记录</param>
    /// <returns>数据保护提供程序</returns>
    /// <exception cref="ArgumentNullException">日志记录器为空时抛出</exception>
    internal static IDataProtectionProvider CreateStateProtectionProvider(string keyDirectory, ILogger logger, FurionProductionSafetyFacts? facts)
    {
        ArgumentNullException.ThrowIfNull(logger);

        try
        {
            _ = Directory.CreateDirectory(keyDirectory);
            return DataProtectionProvider.Create(
                new DirectoryInfo(keyDirectory),
                static configure => configure.SetApplicationName(DataProtectionApplicationName));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(
                exception,
                "The external-login key ring directory '{Directory}' is not writable; login state falls back to an in-process key ring and cannot survive a restart.",
                keyDirectory);
            facts?.MarkExternalLoginKeysEphemeral();
            return new EphemeralDataProtectionProvider();
        }
    }
}
