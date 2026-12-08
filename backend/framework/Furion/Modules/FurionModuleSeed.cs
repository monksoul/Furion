// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Modules;

/// <summary>
/// 模块引擎启动时持有的宿主构建器与日志工厂
/// </summary>
/// <remarks>
/// 日志工厂复用宿主构建器上已登记的日志提供程序与过滤配置。
/// 宿主提供的提供程序实例不随种子释放。
/// </remarks>
internal sealed class FurionModuleSeed : IDisposable
{
    /// <summary>
    /// 释放标记，0 未释放，1 已释放
    /// </summary>
    private int _disposed;

    /// <summary>
    /// 装配期日志服务容器
    /// </summary>
    private ServiceProvider? _loggingServices;

    /// <summary>
    /// 装配期日志工厂
    /// </summary>
    private readonly ILoggerFactory _loggers;

    /// <summary>
    /// 转发日志工厂
    /// </summary>
    private readonly FurionForwardingLoggerFactory _forwarding;

    /// <summary>
    /// 初始化引擎种子
    /// </summary>
    /// <param name="builder">原生宿主构建器</param>
    /// <exception cref="ArgumentNullException">宿主构建器为空时抛出</exception>
    public FurionModuleSeed(WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        Builder = builder;
        _forwarding = new FurionForwardingLoggerFactory(() => CreateHostLoggers(builder, out _loggingServices));
        _loggers = _forwarding;
    }

    /// <summary>
    /// 按宿主日志登记创建装配期日志工厂
    /// </summary>
    /// <remarks>
    /// 复制日志提供程序与选项登记。
    /// 不复制日志工厂。
    /// </remarks>
    /// <param name="builder">原生宿主构建器</param>
    /// <param name="services">实际构建的日志服务容器</param>
    /// <returns>装配期日志工厂</returns>
    private static ILoggerFactory CreateHostLoggers(WebApplicationBuilder builder, out ServiceProvider services)
    {
        var loggingServices = new ServiceCollection();
        foreach (var descriptor in builder.Services)
        {
            var serviceNamespace = descriptor.ServiceType.Namespace ?? string.Empty;
            if (descriptor.ServiceType == typeof(ILoggerFactory))
            {
                continue;
            }

            if (descriptor.ServiceType != typeof(ILoggerProvider)
                && !serviceNamespace.StartsWith("Microsoft.Extensions.Logging", StringComparison.Ordinal)
                && !serviceNamespace.StartsWith("Microsoft.Extensions.Options", StringComparison.Ordinal)
                && !typeof(ILoggerProvider).IsAssignableFrom(descriptor.ServiceType))
            {
                continue;
            }

            if (descriptor.ServiceType == typeof(ILoggerProvider))
            {
                if (descriptor.ImplementationInstance is ILoggerProvider sharedInstance)
                {
                    loggingServices.Add(ServiceDescriptor.Singleton<ILoggerProvider>(new SharedLoggerProvider(sharedInstance)));
                    continue;
                }

                if (descriptor.ImplementationFactory is { } sharedFactory)
                {
                    loggingServices.Add(ServiceDescriptor.Describe(typeof(ILoggerProvider),
                        provider => new SharedLoggerProvider((ILoggerProvider)sharedFactory(provider)), descriptor.Lifetime));
                    continue;
                }
            }

            loggingServices.Add(descriptor);
        }

        loggingServices.AddSingleton<IConfiguration>(builder.Configuration);
        loggingServices.AddLogging();
        services = loggingServices.BuildServiceProvider();
        return services.GetRequiredService<ILoggerFactory>();
    }

    /// <summary>
    /// 原生宿主构建器
    /// </summary>
    public WebApplicationBuilder Builder { get; }

    /// <summary>
    /// 模块上下文共享的日志工厂
    /// </summary>
    public ILoggerFactory Loggers => _loggers;

    /// <summary>
    /// 无宿主构建器时使用的空日志工厂
    /// </summary>
    public static ILoggerFactory NullLoggers { get; } = NullLoggerFactory.Instance;

    /// <summary>
    /// 换用宿主日志工厂
    /// </summary>
    /// <param name="factory">宿主日志工厂</param>
    /// <exception cref="ArgumentNullException">工厂为空时抛出</exception>
    internal void AttachHostLoggers(ILoggerFactory factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        _forwarding.Attach(factory);
    }

    /// <summary>
    /// 释放启动期日志服务容器
    /// </summary>
    /// <remarks>
    /// 重复释放无副作用。
    /// 释放后不得再经这个工厂创建日志记录器。
    /// </remarks>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _loggingServices?.Dispose();
            _loggingServices = null;
        }
    }

    /// <summary>
    /// 不释放共享实例的日志提供程序
    /// </summary>
    /// <param name="inner">宿主提供的日志提供程序</param>
    private sealed class SharedLoggerProvider(ILoggerProvider inner) : ILoggerProvider
    {
        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => inner.CreateLogger(categoryName);

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}
