// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Furion.Tests.ModuleFixtures;

/// <summary>
/// 测试夹具用到的配置键
/// </summary>
/// <remarks>
/// 常量值是完整配置键，测试在启动宿主前写入，之后全程只读。
/// 失败与挂死两个开关的值等于夹具类型名才生效。
/// 批量注册的键取要注册的服务条数，缺失时都不触发。
/// </remarks>
public static class ModuleFixtureKeys
{
    /// <summary>
    /// 触发失败模块的配置键
    /// </summary>
    public const string FailModule = "Furion:Tests:FailModule";

    /// <summary>
    /// 批量注册服务条数的配置键
    /// </summary>
    public const string BulkRegistrations = "Furion:Tests:BulkRegistrations";

    /// <summary>
    /// 触发挂死模块的配置键
    /// </summary>
    public const string HangModule = "Furion:Tests:HangModule";

    /// <summary>
    /// 构建期等待毫秒数的配置键
    /// </summary>
    public const string SlowBuilderMilliseconds = "Furion:Tests:SlowBuilderMilliseconds";

    /// <summary>
    /// 应用期等待毫秒数的配置键
    /// </summary>
    public const string SlowAppMilliseconds = "Furion:Tests:SlowAppMilliseconds";

    /// <summary>
    /// 开启服务账测试模块的配置键
    /// </summary>
    public const string LedgerModules = "Furion:Tests:LedgerModules";
}

/// <summary>
/// 挂死夹具的同步门与武装标志
/// </summary>
/// <remarks>
/// 挂死模块在同步门处阻塞，测试结束调用 <see cref="Release" /> 放行并复位门与武装标志。
/// 只有武装标志等于挂死模块类型名时，构造期挂死才生效，其余情况构造立即返回，不阻塞。
/// </remarks>
public static class ModuleFixtureHangs
{
    /// <summary>
    /// 挂死模块等待的同步门
    /// </summary>
    public static readonly ManualResetEventSlim Gate = new(false);

    /// <summary>
    /// 武装为构造挂死的模块类型名
    /// </summary>
    public static string? ArmedConstructor { get; set; }

    /// <summary>
    /// 放行挂死模块并复位门与武装标志
    /// </summary>
    public static void Release()
    {
        Gate.Set();
        Gate.Reset();
        ArmedConstructor = null;
    }
}

/// <summary>
/// 模块夹具探针
/// </summary>
/// <remarks>
/// 夹具模块把装配与启动的事实记到本探针，测试读取记录做断言，顺序按写入先后依次排列。
/// 记录加锁读写，多个模块同时写入时不会互相覆盖，读取时拿到的是当时的一份完整副本。
/// </remarks>
public static class ModuleFixtureProbe
{
    /// <summary>
    /// 探针事件锁
    /// </summary>
    private static readonly Lock s_gate = new();

    /// <summary>
    /// 探针事件
    /// </summary>
    private static readonly List<string> s_events = [];

    /// <summary>
    /// 记录探针事件
    /// </summary>
    /// <param name="value">事件值</param>
    public static void Record(string value)
    {
        lock (s_gate)
        {
            s_events.Add(value);
        }
    }

    /// <summary>
    /// 取探针事件快照
    /// </summary>
    /// <returns>事件快照</returns>
    public static IReadOnlyList<string> Snapshot()
    {
        lock (s_gate)
        {
            return [.. s_events];
        }
    }

    /// <summary>
    /// 清空探针事件
    /// </summary>
    public static void Reset()
    {
        lock (s_gate)
        {
            s_events.Clear();
        }
    }
}

/// <summary>
/// 夹具服务契约
/// </summary>
/// <remarks>
/// 契约是调用方与实现之间的稳定约定，测试只依赖本接口取固定值，完全不关心实现类型。
/// 实现由 <see cref="ServiceRegistrationModule" /> 在构建期注册，应用期直接解析。
/// </remarks>
public interface IModuleFixtureService
{
    /// <summary>
    /// 读取夹具的固定值
    /// </summary>
    /// <returns>固定值</returns>
    string Read();
}

/// <summary>
/// 夹具服务实现
/// </summary>
/// <remarks>
/// 每次构造都往探针写一条类型名记录。
/// 读取固定返回 <c>fixture</c>，只证明服务可以解析。
/// </remarks>
public sealed class ModuleFixtureService : IModuleFixtureService
{
    /// <summary>
    /// 创建夹具服务并往探针写一条记录
    /// </summary>
    public ModuleFixtureService() => ModuleFixtureProbe.Record(nameof(ModuleFixtureService));

    /// <summary>
    /// 读取夹具的固定值
    /// </summary>
    /// <returns>固定值</returns>
    public string Read() => "fixture";
}

/// <summary>
/// 重复注册标记契约
/// </summary>
/// <remarks>
/// 接口不含成员，只占一个服务类型，便于把同一实现按不同条数重复注册做对照。
/// 测试靠注册条数或解析到的实例确认重复注册的表现，判定结果完全不依赖标记自身的成员。
/// </remarks>
public interface IModuleFixtureMarker;

/// <summary>
/// 重复注册标记实现
/// </summary>
/// <remarks>
/// 同一类型被多次注册时，每条注册各建一个实例，实例之间没有关联也不共享任何状态和属性。
/// 测试解析全部实例来核对注册条数，注册条数的多少能直接反映批量注册模块的执行结果。
/// </remarks>
public sealed class ModuleFixtureMarker : IModuleFixtureMarker;

/// <summary>
/// 首个探针托管服务
/// </summary>
/// <remarks>
/// 启动时往探针写一条类型名记录。
/// 停止阶段不做任何事，直接返回已完成任务。
/// </remarks>
public sealed class ProbeHostedServiceAlpha : IHostedService
{
    /// <summary>
    /// 启动探针托管服务
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        ModuleFixtureProbe.Record(nameof(ProbeHostedServiceAlpha));
        return Task.CompletedTask;
    }

    /// <summary>
    /// 停止探针托管服务
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// 次个探针托管服务
/// </summary>
/// <remarks>
/// 启动时往探针写一条类型名记录。
/// 停止阶段不做任何事，直接返回已完成任务。
/// </remarks>
public sealed class ProbeHostedServiceBeta : IHostedService
{
    /// <summary>
    /// 启动探针托管服务
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        ModuleFixtureProbe.Record(nameof(ProbeHostedServiceBeta));
        return Task.CompletedTask;
    }

    /// <summary>
    /// 停止探针托管服务
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// 不声明顺序依赖的独立模块
/// </summary>
/// <remarks>
/// 独立模块不贴 <c>FurionModule</c> 特性，排序时按类型全名序数决定先后顺序。
/// </remarks>
public sealed class AlphaModule : IFurionModule;

/// <summary>
/// 不声明顺序依赖的独立模块
/// </summary>
/// <remarks>
/// 独立模块不贴 <c>FurionModule</c> 特性，排序时按类型全名序数决定先后顺序。
/// </remarks>
public sealed class BetaModule : IFurionModule;

/// <summary>
/// 声明排在独立模块之后的模块
/// </summary>
/// <remarks>
/// 特性里的 <c>After</c> 指向 <see cref="AlphaModule" />，本类型必须排在它后面。
/// </remarks>
[FurionModule(After = [typeof(AlphaModule)])]
public sealed class GammaModule : IFurionModule;

/// <summary>
/// 声明排在独立模块之前的模块
/// </summary>
/// <remarks>
/// 特性里的 <c>Before</c> 指向 <see cref="BetaModule" />，本类型必须排在它前面。
/// </remarks>
[FurionModule(Before = [typeof(BetaModule)])]
public sealed class DeltaModule : IFurionModule;

/// <summary>
/// 注册夹具服务的构建期模块
/// </summary>
/// <remarks>
/// 构建期把 <see cref="IModuleFixtureService" /> 注册为单例，同一宿主里只生成一个实例。
/// 应用期可以解析到同一个服务实例。
/// </remarks>
public sealed class ServiceRegistrationModule : IFurionModule
{
    /// <summary>
    /// 注册夹具服务
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    public void ConfigureBuilder(FurionModuleBuilderContext context) => context.Services.AddSingleton<IModuleFixtureService, ModuleFixtureService>();
}

/// <summary>
/// 重复注册同一服务类型的模块
/// </summary>
/// <remarks>
/// 构建期连续两次注册同一服务类型。
/// 后注册的覆盖先注册的，注册条数仍为两条。
/// </remarks>
public sealed class DuplicateRegistrationModule : IFurionModule
{
    /// <summary>
    /// 两次注册同一服务类型
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddSingleton<IModuleFixtureMarker, ModuleFixtureMarker>();
        context.Services.AddSingleton<IModuleFixtureMarker, ModuleFixtureMarker>();
    }
}

/// <summary>
/// 按配置条数批量注册服务的模块
/// </summary>
/// <remarks>
/// 注册条数取自 <c>BulkRegistrations</c> 配置键。
/// 配置缺失或小于 1 时不注册。
/// </remarks>
public sealed class BulkRegistrationModule : IFurionModule
{
    /// <summary>
    /// 按配置键批量注册服务
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        if (context.Configuration.GetValue<int?>(ModuleFixtureKeys.BulkRegistrations) is { } count && count > 0)
        {
            for (var index = 0; index < count; index++)
            {
                context.Services.AddSingleton<IModuleFixtureMarker, ModuleFixtureMarker>();
            }
        }
    }
}

/// <summary>
/// 注册首个探针托管服务的模块
/// </summary>
/// <remarks>
/// 声明排在次个探针托管服务模块之后。
/// 注册顺序由声明里的依赖决定。
/// </remarks>
[FurionModule(After = [typeof(HostedServiceBetaModule)])]
public sealed class HostedServiceAlphaModule : IFurionModule
{
    /// <summary>
    /// 注册首个探针托管服务
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    public void ConfigureBuilder(FurionModuleBuilderContext context) => context.Services.AddHostedService<ProbeHostedServiceAlpha>();
}

/// <summary>
/// 注册次个探针托管服务的模块
/// </summary>
/// <remarks>
/// 不声明顺序依赖，固定排在其余托管服务模块之前。
/// 本类型只注册次个探针托管服务。
/// </remarks>
public sealed class HostedServiceBetaModule : IFurionModule
{
    /// <summary>
    /// 注册次个探针托管服务
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    public void ConfigureBuilder(FurionModuleBuilderContext context) => context.Services.AddHostedService<ProbeHostedServiceBeta>();
}

/// <summary>
/// 首个两期探针模块
/// </summary>
/// <remarks>
/// 构建期与应用期各记一次调用，两期共用同一个模块实例。
/// 两期调用计数从 1 开始依次递增。
/// </remarks>
public sealed class PhaseAlphaModule : IFurionModule
{
    /// <summary>
    /// 两期调用计数
    /// </summary>
    private int _calls;

    /// <summary>
    /// 记录构建期调用
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        _calls++;
        context.Services.AddSingleton(new PhaseAlphaMarker());
        ModuleFixtureProbe.Record("builder:" + nameof(PhaseAlphaModule) + ":" + _calls);
    }

    /// <summary>
    /// 记录应用期调用
    /// </summary>
    /// <param name="context">模块应用期上下文</param>
    public void ConfigureApp(FurionModuleAppContext context)
    {
        _calls++;
        ModuleFixtureProbe.Record("app:" + nameof(PhaseAlphaModule) + ":" + _calls);
    }
}

/// <summary>
/// 次个两期探针模块
/// </summary>
/// <remarks>
/// 声明排在首个两期探针模块之后，两期调用保持固定顺序。
/// 两期共用同一个模块实例，调用计数连续递增且不重置。
/// </remarks>
[FurionModule(After = [typeof(PhaseAlphaModule)])]
public sealed class PhaseBetaModule : IFurionModule
{
    /// <summary>
    /// 两期调用计数
    /// </summary>
    private int _calls;

    /// <summary>
    /// 记录构建期调用
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        _calls++;
        context.Services.AddSingleton(new PhaseBetaMarker());
        ModuleFixtureProbe.Record("builder:" + nameof(PhaseBetaModule) + ":" + _calls);
    }

    /// <summary>
    /// 记录应用期调用
    /// </summary>
    /// <param name="context">模块应用期上下文</param>
    public void ConfigureApp(FurionModuleAppContext context)
    {
        _calls++;
        ModuleFixtureProbe.Record("app:" + nameof(PhaseBetaModule) + ":" + _calls);
    }
}

/// <summary>
/// 首个两期探针模块在构建期注册的标记
/// </summary>
/// <remarks>
/// 标记类型没有成员，区分两个两期探针模块各自的构建期注册来源。
/// </remarks>
public sealed class PhaseAlphaMarker;

/// <summary>
/// 次个两期探针模块在构建期注册的标记
/// </summary>
/// <remarks>
/// 标记类型没有成员，区分两个两期探针模块各自的构建期注册来源。
/// </remarks>
public sealed class PhaseBetaMarker;

/// <summary>
/// 在应用期挂根端点与短路中间件的模块
/// </summary>
/// <remarks>
/// 应用期模块挂的是宿主根路由与根管道，两个探测路径都不带插件公开前缀。
/// 这些端点随宿主重启装卸，不能热拔插。
/// </remarks>
public sealed class AppEndpointModule : IFurionModule
{
    /// <summary>
    /// 挂不带插件公开前缀的根端点与短路中间件
    /// </summary>
    /// <param name="context">模块应用期上下文</param>
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.MapGet("/fixture-wired-endpoint", () => "endpoint-ok");
        context.App.Use(async (httpContext, next) =>
        {
            if (httpContext.Request.Path == "/fixture-wired-middleware")
            {
                await httpContext.Response.WriteAsync("middleware-ok");
                return;
            }

            await next();
        });
    }
}

/// <summary>
/// 按配置键触发的构建期失败模块
/// </summary>
/// <remarks>
/// <c>FailModule</c> 等于本类型名时，构建期抛出 <see cref="InvalidOperationException" />。
/// </remarks>
public sealed class ThrowingModule : IFurionModule
{
    /// <summary>
    /// 按配置键触发构建期异常
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    /// <exception cref="InvalidOperationException"><c>FailModule</c> 配置为本类型名时抛出</exception>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        if (context.Configuration.GetValue<string>(ModuleFixtureKeys.FailModule) == nameof(ThrowingModule))
        {
            throw new InvalidOperationException("Module fixture builder failure.");
        }
    }
}

/// <summary>
/// 按配置键触发的应用期失败模块
/// </summary>
/// <remarks>
/// <c>FailModule</c> 等于本类型名时，应用期抛出 <see cref="InvalidOperationException" />。
/// </remarks>
public sealed class ThrowingAppModule : IFurionModule
{
    /// <summary>
    /// 按配置键触发应用期异常
    /// </summary>
    /// <param name="context">模块应用期上下文</param>
    /// <exception cref="InvalidOperationException"><c>FailModule</c> 配置为本类型名时抛出</exception>
    public void ConfigureApp(FurionModuleAppContext context)
    {
        if (context.Configuration.GetValue<string>(ModuleFixtureKeys.FailModule) == nameof(ThrowingAppModule))
        {
            throw new InvalidOperationException("Module fixture app failure.");
        }
    }
}

/// <summary>
/// 可释放的应用期模块
/// </summary>
/// <remarks>
/// 记录是否在装配计划释放时被释放。
/// </remarks>
public sealed class DisposableAppModule : IFurionModule, IDisposable
{
    /// <summary>
    /// 已释放标记
    /// </summary>
    private static int s_disposed;

    /// <summary>
    /// 是否已释放
    /// </summary>
    public static bool Disposed => Volatile.Read(ref s_disposed) == 1;

    /// <summary>
    /// 重置释放标记
    /// </summary>
    public static void ResetDisposed() => Interlocked.Exchange(ref s_disposed, 0);

    /// <summary>
    /// 应用期无动作
    /// </summary>
    /// <param name="context">模块应用期上下文</param>
    public void ConfigureApp(FurionModuleAppContext context) => _ = context;

    /// <inheritdoc />
    public void Dispose() => Interlocked.Exchange(ref s_disposed, 1);
}

/// <summary>
/// 首次应用期失败、重试成功的模块
/// </summary>
/// <remarks>
/// <c>FailModule</c> 等于本类型名时，首次应用期抛出 <see cref="InvalidOperationException" />，后续成功。
/// </remarks>
public sealed class ThrowingOnceAppModule : IFurionModule
{
    /// <summary>
    /// 武装后的应用期调用次数
    /// </summary>
    private static int s_configureAppCalls;

    /// <summary>
    /// 武装后的应用期调用次数
    /// </summary>
    public static int ConfigureAppCalls => Volatile.Read(ref s_configureAppCalls);

    /// <summary>
    /// 重置调用次数
    /// </summary>
    public static void ResetConfigureAppCalls() => Interlocked.Exchange(ref s_configureAppCalls, 0);

    /// <summary>
    /// 首次调用抛出应用期异常，后续调用成功
    /// </summary>
    /// <param name="context">模块应用期上下文</param>
    /// <exception cref="InvalidOperationException">武装后的第一次调用时抛出</exception>
    public void ConfigureApp(FurionModuleAppContext context)
    {
        if (context.Configuration.GetValue<string>(ModuleFixtureKeys.FailModule) != nameof(ThrowingOnceAppModule))
        {
            return;
        }

        if (Interlocked.Increment(ref s_configureAppCalls) == 1)
        {
            throw new InvalidOperationException("Module fixture first app failure.");
        }
    }
}

/// <summary>
/// 在构造期挂死的模块
/// </summary>
/// <remarks>
/// 武装标志等于本类型名时，模块构造器在同步门上最多等待 30 秒，等待结束才返回。
/// </remarks>
public sealed class HangingConstructorModule : IFurionModule
{
    /// <summary>
    /// 武装后在构造处阻塞
    /// </summary>
    public HangingConstructorModule()
    {
        if (ModuleFixtureHangs.ArmedConstructor == nameof(HangingConstructorModule))
        {
            ModuleFixtureHangs.Gate.Wait(TimeSpan.FromSeconds(30));
        }
    }
}

/// <summary>
/// 按配置键触发的构建期挂死模块
/// </summary>
/// <remarks>
/// <c>HangModule</c> 等于本类型名时，构建期在同步门上最多等待 30 秒。
/// </remarks>
public sealed class HangingBuilderModule : IFurionModule
{
    /// <summary>
    /// 武装后在构建期阻塞
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        if (context.Configuration.GetValue<string>(ModuleFixtureKeys.HangModule) == nameof(HangingBuilderModule))
        {
            ModuleFixtureHangs.Gate.Wait(TimeSpan.FromSeconds(30));
        }
    }
}

/// <summary>
/// 按配置键触发的应用期挂死模块
/// </summary>
/// <remarks>
/// <c>HangModule</c> 等于本类型名时，应用期在同步门上最多等待 30 秒。
/// </remarks>
public sealed class HangingAppModule : IFurionModule
{
    /// <summary>
    /// 武装后在应用期阻塞
    /// </summary>
    /// <param name="context">模块应用期上下文</param>
    public void ConfigureApp(FurionModuleAppContext context)
    {
        if (context.Configuration.GetValue<string>(ModuleFixtureKeys.HangModule) == nameof(HangingAppModule))
        {
            ModuleFixtureHangs.Gate.Wait(TimeSpan.FromSeconds(30));
        }
    }
}

/// <summary>
/// 顺序探针，类型名按序数排在最前
/// </summary>
/// <remarks>
/// 不声明顺序依赖，按类型全名序数参与排序。
/// 本类型不注册服务也不写探针记录。
/// </remarks>
public sealed class AaaTailModule : IFurionModule;

/// <summary>
/// 顺序探针，类型名按序数排在 Aaa 之后
/// </summary>
/// <remarks>
/// 不声明顺序依赖，按类型全名序数参与排序。
/// 本类型不注册服务也不写探针记录。
/// </remarks>
public sealed class AabRelayModule : IFurionModule;

/// <summary>
/// 顺序探针，类型名按序数排在 Aab 之后
/// </summary>
/// <remarks>
/// 不声明顺序依赖，按类型全名序数参与排序。
/// 本类型不注册服务也不写探针记录。
/// </remarks>
public sealed class AacSinkModule : IFurionModule;

/// <summary>
/// 顺序探针，类型名按序数排在 Aac 之后
/// </summary>
/// <remarks>
/// 不声明顺序依赖，按类型全名序数参与排序。
/// 本类型不注册服务也不写探针记录。
/// </remarks>
public sealed class BaaRingOneModule : IFurionModule;

/// <summary>
/// 顺序探针，类型名按序数排在 Baa 之后
/// </summary>
/// <remarks>
/// 不声明顺序依赖，按类型全名序数参与排序。
/// 本类型不注册服务也不写探针记录。
/// </remarks>
public sealed class BabRingTwoModule : IFurionModule;

/// <summary>
/// 顺序探针，类型名按序数排在最后
/// </summary>
/// <remarks>
/// 不声明顺序依赖，按类型全名序数参与排序。
/// 本类型不注册服务也不写探针记录。
/// </remarks>
public sealed class BacRingThreeModule : IFurionModule;

/// <summary>
/// 抽象模块声明
/// </summary>
/// <remarks>
/// 抽象类型不能实例化，自动发现与装配都跳过它。
/// </remarks>
public abstract class AbstractFixtureModule : IFurionModule;

/// <summary>
/// 接口式模块声明
/// </summary>
/// <remarks>
/// 接口类型不能实例化，自动发现与装配都跳过它。
/// </remarks>
public interface IInterfaceFixtureModule : IFurionModule;

/// <summary>
/// 值类型模块声明
/// </summary>
/// <remarks>
/// 值类型声明由自动发现跳过，不参与装配。
/// </remarks>
public struct StructFixtureModule : IFurionModule;

/// <summary>
/// 开放泛型模块声明
/// </summary>
/// <remarks>
/// 未关闭的泛型类型没有可用构造，自动发现跳过它。
/// </remarks>
/// <typeparam name="T">泛型参数</typeparam>
public sealed class GenericFixtureModule<T> : IFurionModule;

/// <summary>
/// 测试入口使用的宿主模块，覆盖两期装配
/// </summary>
/// <remarks>
/// 用 <c>FurionModule</c> 特性登记，覆盖构建期与应用期两期装配。
/// 构建期注册 <c>object</c> 标记，应用期解析它并往管道属性写标记值。
/// 静态计数与标记会跨测试累积，读取前必须由测试复位。
/// </remarks>
[FurionModule]
public sealed class EntryHostModule : IFurionModule
{
    /// <summary>
    /// 构建期调用次数
    /// </summary>
    public static int BuilderPhaseCalls;

    /// <summary>
    /// 应用期调用次数
    /// </summary>
    public static int AppPhaseCalls;

    /// <summary>
    /// 构建期注册的标记服务
    /// </summary>
    public static readonly object Marker = new();

    /// <summary>
    /// 应用期从服务提供器解析到的标记
    /// </summary>
    public static object? ResolvedMarker;

    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        BuilderPhaseCalls++;
        context.Services.AddSingleton(Marker);
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        AppPhaseCalls++;
        ResolvedMarker = context.ApplicationServices.GetRequiredService<object>();
        ((IApplicationBuilder)context.App).Properties["furion-module"] = "done";
    }
}

/// <summary>
/// 按配置键等待的模块夹具辅助
/// </summary>
public static class ModuleFixtureDelays
{
    /// <summary>
    /// 配置键取到正毫秒数时等待该时长
    /// </summary>
    /// <param name="configuration">宿主配置</param>
    /// <param name="key">配置键</param>
    public static void Wait(IConfiguration configuration, string key)
    {
        if (configuration.GetValue<int?>(key) is > 0 and var milliseconds)
        {
            Thread.Sleep(milliseconds); // furion-wait-discipline-ignore: bounded by test configuration | 为何有界: 等待毫秒数由测试配置键给定且不超过 2 秒
        }
    }
}

/// <summary>
/// 两期各按配置键等待的慢速模块基类
/// </summary>
/// <remarks>
/// 构建期读取 <c>SlowBuilderMilliseconds</c> 配置键，应用期读取 <c>SlowAppMilliseconds</c> 配置键。
/// 两个配置键都不存在时两期立即返回。
/// </remarks>
public abstract class SlowPhasedModuleBase : IFurionModule
{
    /// <summary>
    /// 构建期按配置键等待
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    public void ConfigureBuilder(FurionModuleBuilderContext context) => ModuleFixtureDelays.Wait(context.Configuration, ModuleFixtureKeys.SlowBuilderMilliseconds);

    /// <summary>
    /// 应用期按配置键等待
    /// </summary>
    /// <param name="context">模块应用期上下文</param>
    public void ConfigureApp(FurionModuleAppContext context) => ModuleFixtureDelays.Wait(context.Configuration, ModuleFixtureKeys.SlowAppMilliseconds);
}

/// <summary>
/// 慢速模块甲
/// </summary>
public sealed class SlowPhasedAlphaModule : SlowPhasedModuleBase;

/// <summary>
/// 慢速模块乙
/// </summary>
public sealed class SlowPhasedBetaModule : SlowPhasedModuleBase;

/// <summary>
/// 服务账测试模块甲的服务契约
/// </summary>
public interface ILedgerAlphaService;

/// <summary>
/// 服务账测试模块甲的默认服务实现
/// </summary>
public sealed class LedgerAlphaService : ILedgerAlphaService;

/// <summary>
/// 服务账测试模块甲的备用服务实现
/// </summary>
public sealed class LedgerAlphaFallbackService : ILedgerAlphaService;

/// <summary>
/// 服务账测试模块乙的服务契约
/// </summary>
public interface ILedgerBetaService;

/// <summary>
/// 服务账测试模块乙的服务实现
/// </summary>
public sealed class LedgerBetaService : ILedgerBetaService;

/// <summary>
/// 服务账测试两个模块共用的服务契约
/// </summary>
public interface ILedgerSharedService;

/// <summary>
/// 服务账测试模块甲注册的共用服务实现
/// </summary>
public sealed class LedgerSharedAlphaService : ILedgerSharedService;

/// <summary>
/// 服务账测试模块乙注册的共用服务实现
/// </summary>
public sealed class LedgerSharedBetaService : ILedgerSharedService;

/// <summary>
/// 服务账测试模块甲注册后被删除的服务契约
/// </summary>
public interface ILedgerRemovedService;

/// <summary>
/// 服务账测试模块甲注册后被删除的服务实现
/// </summary>
public sealed class LedgerRemovedService : ILedgerRemovedService;

/// <summary>
/// 服务账测试模块甲
/// </summary>
/// <remarks>
/// <c>LedgerModules</c> 配置键开启时注册四个服务。
/// </remarks>
public sealed class LedgerAlphaModule : IFurionModule
{
    /// <summary>
    /// 注册四个服务
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        if (!context.Configuration.GetValue<bool>(ModuleFixtureKeys.LedgerModules))
        {
            return;
        }

        context.Services.AddSingleton<ILedgerAlphaService, LedgerAlphaService>();
        context.Services.AddSingleton<ILedgerAlphaService, LedgerAlphaFallbackService>();
        context.Services.AddSingleton<ILedgerSharedService, LedgerSharedAlphaService>();
        context.Services.AddSingleton<ILedgerRemovedService, LedgerRemovedService>();
    }
}

/// <summary>
/// 服务账测试模块乙
/// </summary>
/// <remarks>
/// <c>LedgerModules</c> 配置键开启时删除模块甲的部分注册，再注册自己的两个服务。
/// </remarks>
[FurionModule(After = [typeof(LedgerAlphaModule)])]
public sealed class LedgerBetaModule : IFurionModule
{
    /// <summary>
    /// 删除模块甲的部分注册并注册自己的服务
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        if (!context.Configuration.GetValue<bool>(ModuleFixtureKeys.LedgerModules))
        {
            return;
        }

        var alpha = context.Services.FirstOrDefault(static descriptor => descriptor.ServiceType == typeof(ILedgerAlphaService));
        if (alpha is not null)
        {
            _ = context.Services.Remove(alpha);
        }

        var removed = context.Services.FirstOrDefault(static descriptor => descriptor.ServiceType == typeof(ILedgerRemovedService));
        if (removed is not null)
        {
            _ = context.Services.Remove(removed);
        }

        context.Services.AddSingleton<ILedgerBetaService, LedgerBetaService>();
        context.Services.AddSingleton<ILedgerSharedService, LedgerSharedBetaService>();
    }
}
