// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Furion.Tests.BackgroundFixtures;

/// <summary>
/// 后台服务规模夹具的配置键
/// </summary>
/// <remarks>
/// 只提供测试与夹具模块共用的键名常量。
/// </remarks>
public static class BackgroundFixtureKeys
{
    /// <summary>
    /// 后台服务注册规模的配置键
    /// </summary>
    public const string Scale = "Furion:Tests:BackgroundScale";
}

/// <summary>
/// 后台服务规模夹具的启动与停止计数
/// </summary>
/// <remarks>
/// 每个后台服务启动时登记，停止时注销，测试按计数与本对象持有的强引用断言规模与残留。
/// </remarks>
public static class BackgroundScaleTracker
{
    /// <summary>
    /// 启动计数锁
    /// </summary>
    private static readonly Lock s_startedGate = new();

    /// <summary>
    /// 停止计数锁
    /// </summary>
    private static readonly Lock s_stoppedGate = new();

    /// <summary>
    /// 实例引用锁
    /// </summary>
    private static readonly Lock s_instancesGate = new();

    /// <summary>
    /// 首个启动失败的异常
    /// </summary>
    private static Exception? s_failure;

    /// <summary>
    /// 已启动实例
    /// </summary>
    private static readonly List<ScaleBackgroundService> s_instances = [];

    /// <summary>
    /// 已启动数
    /// </summary>
    public static int Started { get; private set; }

    /// <summary>
    /// 已停止数
    /// </summary>
    public static int Stopped { get; private set; }

    /// <summary>
    /// 首个启动失败的异常，无失败时为空
    /// </summary>
    public static Exception? Failure
    {
        get
        {
            lock (s_startedGate)
            {
                return s_failure;
            }
        }
    }

    /// <summary>
    /// 持有过的实例引用快照
    /// </summary>
    public static IReadOnlyList<ScaleBackgroundService> Instances
    {
        get
        {
            lock (s_instancesGate)
            {
                return [.. s_instances];
            }
        }
    }

    /// <summary>
    /// 复位计数与引用
    /// </summary>
    public static void Reset()
    {
        lock (s_startedGate)
        {
            Started = 0;
            s_failure = null;
        }

        lock (s_stoppedGate)
        {
            Stopped = 0;
        }

        lock (s_instancesGate)
        {
            s_instances.Clear();
        }
    }

    /// <summary>
    /// 登记启动
    /// </summary>
    /// <param name="service">启动的后台服务实例</param>
    public static void RecordStarted(ScaleBackgroundService service)
    {
        lock (s_instancesGate)
        {
            s_instances.Add(service);
        }

        lock (s_startedGate)
        {
            Started++;
        }
    }

    /// <summary>
    /// 登记停止
    /// </summary>
    public static void RecordStopped()
    {
        lock (s_stoppedGate)
        {
            Stopped++;
        }
    }

    /// <summary>
    /// 登记启动失败
    /// </summary>
    /// <param name="exception">失败异常</param>
    public static void RecordFailure(Exception exception)
    {
        lock (s_startedGate)
        {
            s_failure ??= exception;
        }
    }

    /// <summary>
    /// 读取已启动实例的停止令牌快照
    /// </summary>
    /// <returns>停止令牌快照</returns>
    public static IReadOnlyList<CancellationToken> StopTokens() => [.. Instances.Select(static service => service.StoppingToken)];
}

/// <summary>
/// 规模夹具后台服务，启动后一直等到宿主停止
/// </summary>
/// <remarks>
/// 启动时登记到 BackgroundScaleTracker，停止时也登记一次。
/// 停止令牌在 ExecuteAsync 执行前是空令牌。
/// </remarks>
public class ScaleBackgroundService : BackgroundService
{
    /// <summary>
    /// 实例序号计数
    /// </summary>
    private static int s_sequence;

    /// <summary>
    /// 待执行任务的完成源
    /// </summary>
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// 初始化规模夹具后台服务
    /// </summary>
    public ScaleBackgroundService() => Id = Interlocked.Increment(ref s_sequence);

    /// <summary>
    /// 实例序号
    /// </summary>
    public int Id { get; }

    /// <summary>
    /// 停止令牌，未启动时为空令牌
    /// </summary>
    public CancellationToken StoppingToken { get; private set; }

    /// <summary>
    /// 待执行任务的启动信号
    /// </summary>
    public Task Started => _started.Task;

    /// <inheritdoc />
    public override Task StartAsync(CancellationToken cancellationToken)
    {
        BackgroundScaleTracker.RecordStarted(this);
        _started.TrySetResult();
        return base.StartAsync(cancellationToken);
    }

    /// <inheritdoc />
    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        StoppingToken = stoppingToken;
        return Task.Delay(Timeout.Infinite, stoppingToken);
    }

    /// <inheritdoc />
    public override Task StopAsync(CancellationToken cancellationToken)
    {
        BackgroundScaleTracker.RecordStopped();
        return base.StopAsync(cancellationToken);
    }
}

/// <summary>
/// 按配置规模注册后台服务的夹具模块
/// </summary>
/// <remarks>
/// 注册规模从配置键 <c>Furion:Tests:BackgroundScale</c> 读取。
/// 默认 10000，每个实例都注册成独立的 IHostedService。
/// </remarks>
public sealed class BackgroundScaleModule : IFurionModule
{
    /// <summary>
    /// 注册规模默认值
    /// </summary>
    private const int DefaultScale = 10_000;

    /// <summary>
    /// 按配置规模注册后台服务
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        var scale = context.Configuration.GetValue<int?>(BackgroundFixtureKeys.Scale) ?? DefaultScale;
        if (scale <= 0)
        {
            return;
        }

        var closedTypes = new[]
        {
            typeof(ScaleBackgroundService<Slot1>),
            typeof(ScaleBackgroundService<Slot2>),
            typeof(ScaleBackgroundService<Slot3>),
            typeof(ScaleBackgroundService<Slot4>),
            typeof(ScaleBackgroundService<Slot5>),
            typeof(ScaleBackgroundService<Slot6>),
            typeof(ScaleBackgroundService<Slot7>),
            typeof(ScaleBackgroundService<Slot8>)
        };

        for (var index = 0; index < scale; index++)
        {
            var implementationType = closedTypes[index % closedTypes.Length];
            context.Services.AddSingleton(typeof(IHostedService), implementationType);
        }
    }
}

/// <summary>
/// 泛型槽位后台服务
/// </summary>
/// <remarks>
/// 同一构造后台服务用泛型参数区分成多个实现类型，宿主按实现类型各自实例化。
/// </remarks>
/// <typeparam name="TSlot">槽位类型</typeparam>
public sealed class ScaleBackgroundService<TSlot> : ScaleBackgroundService;

/// <summary>
/// 后台服务的泛型槽位一
/// </summary>
/// <remarks>
/// 没有成员，只区分后台服务的多个实现类型。
/// </remarks>
public sealed class Slot1;

/// <summary>
/// 后台服务的泛型槽位二
/// </summary>
/// <remarks>
/// 没有成员，只区分后台服务的多个实现类型。
/// </remarks>
public sealed class Slot2;

/// <summary>
/// 后台服务的泛型槽位三
/// </summary>
/// <remarks>
/// 没有成员，只区分后台服务的多个实现类型。
/// </remarks>
public sealed class Slot3;

/// <summary>
/// 后台服务的泛型槽位四
/// </summary>
/// <remarks>
/// 没有成员，只区分后台服务的多个实现类型。
/// </remarks>
public sealed class Slot4;

/// <summary>
/// 后台服务的泛型槽位五
/// </summary>
/// <remarks>
/// 没有成员，只区分后台服务的多个实现类型。
/// </remarks>
public sealed class Slot5;

/// <summary>
/// 后台服务的泛型槽位六
/// </summary>
/// <remarks>
/// 没有成员，只区分后台服务的多个实现类型。
/// </remarks>
public sealed class Slot6;

/// <summary>
/// 后台服务的泛型槽位七
/// </summary>
/// <remarks>
/// 没有成员，只区分后台服务的多个实现类型。
/// </remarks>
public sealed class Slot7;

/// <summary>
/// 后台服务的泛型槽位八
/// </summary>
/// <remarks>
/// 没有成员，只区分后台服务的多个实现类型。
/// </remarks>
public sealed class Slot8;

/// <summary>
/// 后台工作真实执行采样的计数与完成信号
/// </summary>
/// <remarks>
/// 统计真实被处理的工作项数与响应停用的服务数。
/// </remarks>
public static class ExecutionSampleTracker
{
    /// <summary>
    /// 计数互斥锁
    /// </summary>
    private static readonly Lock s_gate = new();

    /// <summary>
    /// 已完成工作项计数
    /// </summary>
    private static int s_completedItems;

    /// <summary>
    /// 已响应停用的服务计数
    /// </summary>
    private static int s_stoppedServices;

    /// <summary>
    /// 全部工作完成信号
    /// </summary>
    private static TaskCompletionSource? s_workCompleted;

    /// <summary>
    /// 已完成工作项总数
    /// </summary>
    public static int CompletedItems { get { lock (s_gate) { return s_completedItems; } } }

    /// <summary>
    /// 已响应停用的服务数
    /// </summary>
    public static int StoppedServices { get { lock (s_gate) { return s_stoppedServices; } } }

    /// <summary>
    /// 复位计数并设定期望总工作项数
    /// </summary>
    /// <param name="totalExpected">期望总工作项数</param>
    public static void Reset(int totalExpected)
    {
        lock (s_gate)
        {
            s_completedItems = 0;
            s_stoppedServices = 0;
            s_workCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            TotalExpected = totalExpected;
        }
    }

    /// <summary>
    /// 期望总工作项数
    /// </summary>
    public static int TotalExpected { get; private set; }

    /// <summary>
    /// 全部工作完成的信号
    /// </summary>
    public static Task WorkCompleted
    {
        get { lock (s_gate) { return s_workCompleted?.Task ?? Task.CompletedTask; } }
    }

    /// <summary>
    /// 登记一个工作项完成，达到总数时信号完成
    /// </summary>
    public static void RecordItem()
    {
        var done = false;
        lock (s_gate)
        {
            s_completedItems++;
            done = s_workCompleted is not null && s_completedItems >= TotalExpected;
        }

        if (done)
        {
            s_workCompleted!.TrySetResult();
        }
    }

    /// <summary>
    /// 登记一个服务响应停用
    /// </summary>
    public static void RecordStopped()
    {
        lock (s_gate)
        {
            s_stoppedServices++;
        }
    }
}

/// <summary>
/// 真实处理有界工作项的采样后台服务
/// </summary>
/// <remarks>
/// 启动后逐项处理固定数量工作项并登记，观察到停用令牌即退出。
/// 停用响应时登记一次。
/// </remarks>
public sealed class WorkingBackgroundService : BackgroundService
{
    /// <summary>
    /// 本服务处理的工作项数
    /// </summary>
    private readonly int _workItems;

    /// <summary>
    /// 初始化采样后台服务
    /// </summary>
    /// <param name="workItems">要处理的工作项数</param>
    public WorkingBackgroundService(int workItems) => _workItems = workItems;

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        for (var index = 0; index < _workItems; index++)
        {
            stoppingToken.ThrowIfCancellationRequested();
            ExecutionSampleTracker.RecordItem();
            await Task.Yield();
        }
    }

    /// <inheritdoc />
    public override Task StopAsync(CancellationToken cancellationToken)
    {
        ExecutionSampleTracker.RecordStopped();
        return base.StopAsync(cancellationToken);
    }
}

/// <summary>
/// 注册一组真实执行工作的采样后台服务的模块
/// </summary>
/// <remarks>
/// 注册 8 个后台服务，每个处理固定工作项，在小尺度上验证真实执行与停用响应。
/// </remarks>
public sealed class ExecutionSampleModule : IFurionModule
{
    /// <summary>
    /// 采样服务个数
    /// </summary>
    public const int ServiceCount = 8;

    /// <summary>
    /// 每个采样服务处理的工作项数
    /// </summary>
    public const int WorkItemsPerService = 50;

    /// <summary>
    /// 注册采样后台服务
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        for (var index = 0; index < ServiceCount; index++)
        {
            context.Services.AddSingleton<IHostedService>(new WorkingBackgroundService(WorkItemsPerService));
        }
    }
}
