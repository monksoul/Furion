// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 事件观测采集的测试
/// </summary>
/// <remarks>
/// 只有宿主与框架程序集的载荷才序列化。
/// 共享契约载荷只记类型名，getter 不在发布线程执行。
/// 关闭采集后不写缓冲也不序列化。
/// </remarks>
public sealed class FurionEventCaptureTests
{
    /// <summary>
    /// 验证共享契约载荷只记类型名且不执行 getter
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_SharedContractPayload_RecordsTypeNameWithoutReadingGetters(CancellationToken cancellationToken)
    {
        SharedContractPayload.GetterCalls = 0;
        var buffer = new FurionEventBuffer();
        var bus = CreateBus(buffer);
        bus.Subscribe<SharedContractPayload>((_, _) => Task.CompletedTask);

        await bus.PublishAsync(new SharedContractPayload(), cancellationToken);

        var page = buffer.Query(null, null, null, 1, 10);
        var record = (await Assert.That(page.Items).HasSingleItem())!;
        await Assert.That(SharedContractPayload.GetterCalls).IsEqualTo(0)
            .Because("the payload getter must not run on the publishing thread");
        await Assert.That(record.Data).IsNotNull();
        await Assert.That(record.Data!).Contains(typeof(SharedContractPayload).FullName!);
        await Assert.That(record.Data!).DoesNotContain("secret-value");
    }

    /// <summary>
    /// 验证框架载荷照常序列化为 JSON
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_FrameworkPayload_SerializesJson(CancellationToken cancellationToken)
    {
        var buffer = new FurionEventBuffer();
        var bus = CreateBus(buffer);
        bus.Subscribe<Dictionary<string, string>>((_, _) => Task.CompletedTask);

        await bus.PublishAsync(new Dictionary<string, string> { ["k"] = "v" }, cancellationToken);

        var page = buffer.Query(null, null, null, 1, 10);
        var record = (await Assert.That(page.Items).HasSingleItem())!;
        await Assert.That(record.Data).IsEqualTo("{\"k\":\"v\"}");
    }

    /// <summary>
    /// 验证关闭事件采集后不写缓冲也不序列化
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Publish_EventCaptureDisabled_RecordsNothing(CancellationToken cancellationToken)
    {
        var buffer = new FurionEventBuffer(captureEnabled: false);
        var bus = CreateBus(buffer);
        bus.Subscribe<SharedContractPayload>((_, _) => Task.CompletedTask);

        await bus.PublishAsync(new SharedContractPayload(), cancellationToken);

        await Assert.That(buffer.Count).IsEqualTo(0);
        await Assert.That(buffer.CaptureEnabled).IsFalse();
    }

    /// <summary>
    /// 验证宿主从配置节读取事件采集开关
    /// </summary>
    [Test]
    public async Task Host_EventCaptureDisabled_IsReadFromConfiguration()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Furion:Observability:EventCaptureEnabled"] = "false"
        });
        builder.Configuration.AddFurionConfiguration();
        builder.AddFurion();
        builder.Services.AddSingleton<IFurionConfigurationStore, FurionInMemoryConfigurationStore>();
        using var app = builder.Build();
        app.UseFurion();

        var buffer = app.Services.GetRequiredService<FurionEventBuffer>();
        var observability = app.Services.GetRequiredService<FurionOptions>().Observability;

        await Assert.That(buffer.CaptureEnabled).IsFalse();
        await Assert.That(observability.EventCaptureEnabled).IsFalse();
    }

    /// <summary>
    /// 构造带观测缓冲的事件总线
    /// </summary>
    /// <param name="buffer">事件缓冲</param>
    /// <returns>事件总线</returns>
    private static FurionEventBus CreateBus(FurionEventBuffer buffer) =>
        new(NullLogger<FurionEventBus>.Instance, new FurionTenant(), new FurionEventOptions(), TimeProvider.System, buffer);

    /// <summary>
    /// 模拟共享契约的事件载荷
    /// </summary>
    /// <remarks>
    /// 读取载荷值会累计 getter 调用次数。
    /// </remarks>
    private sealed class SharedContractPayload
    {
        /// <summary>
        /// getter 调用次数
        /// </summary>
        public static int GetterCalls;

        /// <summary>
        /// 载荷值
        /// </summary>
        public string Value
        {
            get
            {
                _ = Interlocked.Increment(ref GetterCalls);
                return "secret-value";
            }
        }
    }
}
