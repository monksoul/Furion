// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Options;

namespace Furion.Tests;

/// <summary>
/// 大脑选项注入面的测试集合
/// </summary>
/// <remarks>
/// 选项在装配期绑定并校验后冻结，三种原生注入面必须给同一个实例，且冻结后拒绝再改。
/// </remarks>
public sealed class FurionOptionsPipelineTests
{
    /// <summary>
    /// 验证 IOptions、IOptionsSnapshot、IOptionsMonitor 给出同一个冻结实例
    /// </summary>
    [Test]
    public async Task Options_ThreeViewsShareFrozenInstance()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion(options => options.RoutePrefix = "/custom");
        using var app = builder.Build();
        using var scope = app.Services.CreateScope();

        var direct = app.Services.GetRequiredService<IOptions<FurionOptions>>().Value;
        var snapshot = scope.ServiceProvider.GetRequiredService<IOptionsSnapshot<FurionOptions>>().Value;
        var monitor = scope.ServiceProvider.GetRequiredService<IOptionsMonitor<FurionOptions>>();

        await Assert.That(snapshot).IsSameReferenceAs(direct);
        await Assert.That(monitor.CurrentValue).IsSameReferenceAs(direct);
        await Assert.That(monitor.Get(Options.DefaultName)).IsSameReferenceAs(direct);
        await Assert.That(monitor.CurrentValue.RoutePrefix).IsEqualTo("/custom");
        var subscription = monitor.OnChange(static (_, _) => { });
        await Assert.That(subscription).IsNotNull();
        subscription.Dispose();
    }

    /// <summary>
    /// 验证分组选项同样三面一致
    /// </summary>
    [Test]
    public async Task GroupedOptions_ThreeViewsShareFrozenInstance()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion(options => options.PluginHost.HealthCheckTimeout = TimeSpan.FromSeconds(7));
        using var app = builder.Build();
        using var scope = app.Services.CreateScope();

        var direct = app.Services.GetRequiredService<IOptions<FurionPluginHostOptions>>().Value;
        var monitor = scope.ServiceProvider.GetRequiredService<IOptionsMonitor<FurionPluginHostOptions>>().CurrentValue;

        await Assert.That(monitor).IsSameReferenceAs(direct);
        await Assert.That(monitor.HealthCheckTimeout).IsEqualTo(TimeSpan.FromSeconds(7));
    }

    /// <summary>
    /// 验证校验冻结后拒绝再改
    /// </summary>
    [Test]
    public async Task Options_AfterValidation_RejectsMutation()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        using var app = builder.Build();
        var options = app.Services.GetRequiredService<FurionOptions>();

        await Assert.That(() => options.RoutePrefix = "/late").ThrowsExactly<NotSupportedException>();
        await Assert.That(() => options.PluginHost = new FurionPluginHostOptions()).ThrowsExactly<NotSupportedException>();
    }
}
