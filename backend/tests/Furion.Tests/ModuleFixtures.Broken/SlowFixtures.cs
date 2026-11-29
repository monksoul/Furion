// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests.ModuleFixtures.Broken;

/// <summary>
/// 超时后仍尝试登记服务的模块
/// </summary>
/// <remarks>
/// 装配动作故意超过限时，验证晚到的服务登记不会落到宿主集合。
/// </remarks>
public sealed class SlowRegistrationModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        Thread.Sleep(1500); // furion-wait-discipline-ignore: fixed slow module | 为何有界: 固定 1.5 秒，模块装配超时兜底
        context.Services.AddSingleton<ISlowRegisteredService, SlowRegisteredService>();
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
    }
}

/// <summary>
/// 超时后晚到的服务契约
/// </summary>
public interface ISlowRegisteredService;

/// <summary>
/// 超时后晚到的服务实现
/// </summary>
public sealed class SlowRegisteredService : ISlowRegisteredService;

/// <summary>
/// 读取异步本地值的模块
/// </summary>
/// <remarks>
/// 验证模块装配保留调用方的执行上下文。
/// </remarks>
public sealed class AmbientProbeModule : IFurionModule
{
    /// <summary>
    /// 装配前由测试写入的异步本地值
    /// </summary>
    public static readonly AsyncLocal<string?> Probe = new();

    /// <summary>
    /// 装配时观察到的异步本地值
    /// </summary>
    public static string? Observed;

    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context) => Observed = Probe.Value;

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
    }
}
