// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 模块服务期与应用期之间传递的装配数据
/// </summary>
internal sealed class FurionModuleComposition
{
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
    public FurionModuleComposition(IServiceCollection services, FurionOptions options, IConfiguration configuration, ILoggerFactory loggerFactory, FurionModulePlan plan, IReadOnlyList<FurionModuleRegistrationRange> ranges, FurionModuleConstructorCache constructorCache)
    {
        Services = services;
        Options = options;
        Configuration = configuration;
        LoggerFactory = loggerFactory;
        Plan = plan;
        Ranges = ranges;
        ConstructorCache = constructorCache;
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
    /// 释放模块实例、构造缓存与共享日志工厂
    /// </summary>
    /// <remarks>
    /// 装配结束后调用，释放后模块日志不再经本工厂。
    /// 重复释放无副作用。
    /// </remarks>
    public void Release()
    {
        Plan.Release();
        ConstructorCache.Release();
        LoggerFactory?.Dispose();
    }
}
