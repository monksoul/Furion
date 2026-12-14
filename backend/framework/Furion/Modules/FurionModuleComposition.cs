// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 模块服务期与应用期之间传递的装配数据
/// </summary>
internal sealed class FurionModuleComposition : IDisposable
{
    /// <summary>
    /// 释放标记，0 未释放，1 已释放
    /// </summary>
    private int _disposed;

    /// <summary>
    /// 装配种子，非空时由本对象负责释放
    /// </summary>
    private readonly FurionModuleSeed? _seed;

    /// <summary>
    /// 初始化装配对象
    /// </summary>
    /// <param name="services">宿主服务集合引用</param>
    /// <param name="options">大脑配置</param>
    /// <param name="configuration">宿主配置</param>
    /// <param name="loggerFactory">模块上下文共享的日志工厂</param>
    /// <param name="plan">装配计划</param>
    /// <param name="ranges">模块注册项集合</param>
    /// <param name="constructorCache">构造委托缓存</param>
    /// <param name="seed">装配种子，非空时由装配对象负责释放，默认空</param>
    public FurionModuleComposition(IServiceCollection services, FurionOptions options, IConfiguration configuration, ILoggerFactory loggerFactory, FurionModulePlan plan, IReadOnlyList<FurionModuleRegistrationRange> ranges, FurionModuleConstructorCache constructorCache, FurionModuleSeed? seed = null)
    {
        Services = services;
        Options = options;
        Configuration = configuration;
        LoggerFactory = loggerFactory;
        Plan = plan;
        Ranges = ranges;
        ConstructorCache = constructorCache;
        _seed = seed;
        HostModuleTypeNames = plan.Descriptors.Select(static descriptor => descriptor.ModuleTypeName).ToHashSet(StringComparer.Ordinal);
        Snapshot = new FurionModuleSnapshot(this);
    }

    /// <summary>
    /// 宿主服务集合引用
    /// </summary>
    public IServiceCollection Services { get; }

    /// <summary>
    /// 大脑配置
    /// </summary>
    public FurionOptions Options { get; }

    /// <summary>
    /// 宿主配置
    /// </summary>
    public IConfiguration Configuration { get; }

    /// <summary>
    /// 模块上下文共享的日志工厂
    /// </summary>
    public ILoggerFactory LoggerFactory { get; }

    /// <summary>
    /// 装配计划
    /// </summary>
    public FurionModulePlan Plan { get; }

    /// <summary>
    /// 宿主侧装配计划里的模块类型全名
    /// </summary>
    /// <remarks>
    /// 含平台模块与宿主模块。
    /// </remarks>
    public IReadOnlySet<string> HostModuleTypeNames { get; }

    /// <summary>
    /// 模块注册项集合
    /// </summary>
    public IReadOnlyList<FurionModuleRegistrationRange> Ranges { get; }

    /// <summary>
    /// 构造委托缓存
    /// </summary>
    public FurionModuleConstructorCache ConstructorCache { get; }

    /// <summary>
    /// 装配快照
    /// </summary>
    public FurionModuleSnapshot Snapshot { get; }

    /// <summary>
    /// 宿主应用构建后换用宿主日志工厂
    /// </summary>
    /// <param name="factory">宿主日志工厂</param>
    internal void AttachHostLoggers(ILoggerFactory factory) => _seed?.AttachHostLoggers(factory);

    /// <summary>
    /// 释放模块实例与构造缓存
    /// </summary>
    /// <remarks>
    /// 应用期结束后调用，模块实例与描述符引用随即释放，装配快照仍可读取。
    /// 日志工厂留到宿主停止时释放，运行期仍可创建日志器。
    /// 重复释放无副作用。
    /// </remarks>
    /// <exception cref="AggregateException">有模块实例释放失败时抛出</exception>
    public void Release()
    {
        try
        {
            Plan.Release();
        }
        finally
        {
            ConstructorCache.Release();
        }
    }

    /// <summary>
    /// 释放模块日志工厂与装配种子
    /// </summary>
    /// <remarks>
    /// 宿主停止后调用，重复释放无副作用。
    /// </remarks>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        if (_seed is not null)
        {
            _seed.Dispose();
        }
        else
        {
            LoggerFactory?.Dispose();
        }
    }
}
