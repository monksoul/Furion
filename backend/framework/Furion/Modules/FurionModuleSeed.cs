// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Modules;

/// <summary>
/// 模块引擎启动时持有的宿主构建器与日志工厂
/// </summary>
/// <remarks>
/// 日志工厂复用宿主构建器上已登记的日志提供程序与过滤配置，随种子释放。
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
    private readonly ServiceProvider? _loggingServices;

    /// <summary>
    /// 初始化引擎种子
    /// </summary>
    /// <param name="builder">原生宿主构建器</param>
    /// <exception cref="ArgumentNullException">宿主构建器为空时抛出</exception>
    public FurionModuleSeed(WebApplicationBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        Builder = builder;
        (_loggingServices, Loggers) = CreateHostLoggers(builder);
    }

    /// <summary>
    /// 按宿主日志登记创建装配期日志工厂
    /// </summary>
    /// <remarks>
    /// 只复制日志与选项登记。
    /// </remarks>
    /// <param name="builder">原生宿主构建器</param>
    /// <returns>日志服务容器与工厂</returns>
    private static (ServiceProvider Services, ILoggerFactory Factory) CreateHostLoggers(WebApplicationBuilder builder)
    {
        var loggingServices = new ServiceCollection();
        foreach (var descriptor in builder.Services)
        {
            var serviceNamespace = descriptor.ServiceType.Namespace ?? string.Empty;
            if (serviceNamespace.StartsWith("Microsoft.Extensions.Logging", StringComparison.Ordinal)
                || serviceNamespace.StartsWith("Microsoft.Extensions.Options", StringComparison.Ordinal)
                || typeof(ILoggerProvider).IsAssignableFrom(descriptor.ServiceType))
            {
                loggingServices.Add(descriptor);
            }
        }

        loggingServices.AddSingleton<IConfiguration>(builder.Configuration);
        loggingServices.AddLogging();
        var services = loggingServices.BuildServiceProvider();
        return (services, services.GetRequiredService<ILoggerFactory>());
    }

    /// <summary>
    /// 原生宿主构建器
    /// </summary>
    public WebApplicationBuilder Builder { get; }

    /// <summary>
    /// 模块上下文共享的日志工厂
    /// </summary>
    public ILoggerFactory Loggers { get; }

    /// <summary>
    /// 无宿主构建器时使用的空日志工厂
    /// </summary>
    public static ILoggerFactory NullLoggers { get; } = NullLoggerFactory.Instance;

    /// <summary>
    /// 释放启动期日志工厂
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
        }
    }
}
