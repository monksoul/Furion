// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Options;

namespace Furion.Tests;

/// <summary>
/// 冻结选项与原生配置覆盖的契约测试
/// </summary>
/// <remarks>
/// 大脑选项在 <c>AddFurion</c> 时冻结。
/// 宿主再登记原生 <c>Configure</c> 或 <c>PostConfigure</c> 时首次读取即拒绝。
/// </remarks>
public sealed class FurionFrozenOptionsNativeConfigureTests
{
    /// <summary>
    /// 验证宿主原生 <c>Configure</c> 被显式拒绝而不是静默失效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HostConfigure_IsHonoredOrRejected(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion(options => options.PluginHost.StartupTimeout = TimeSpan.FromSeconds(42));
        builder.Services.Configure<FurionPluginHostOptions>(configured => configured.StartupTimeout = TimeSpan.FromSeconds(1));
        using var app = builder.Build();

        InvalidOperationException? rejection = null;
        try
        {
            _ = app.Services.GetRequiredService<IOptions<FurionPluginHostOptions>>().Value;
        }
        catch (InvalidOperationException exception)
        {
            rejection = exception;
        }

        await Assert.That(rejection).IsNotNull()
            .Because("a host Configure registration would be silently ignored by the frozen options view, so it must be rejected explicitly.");
        await Assert.That(rejection!.Message).Contains("AddFurion(configure)");
    }

    /// <summary>
    /// 验证原生配置被拒后再次读取仍被拒
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HostConfigure_RejectedOnce_SubsequentReadsStillReject(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        builder.Services.Configure<FurionPluginHostOptions>(configured => configured.StartupTimeout = TimeSpan.FromSeconds(1));
        using var app = builder.Build();
        var monitor = app.Services.GetRequiredService<IOptionsMonitor<FurionPluginHostOptions>>();

        await Assert.That(() => monitor.CurrentValue).ThrowsExactly<InvalidOperationException>();
        await Assert.That(() => monitor.CurrentValue).ThrowsExactly<InvalidOperationException>()
            .Because("a rejected native configuration must keep rejecting instead of being marked validated");
    }

    /// <summary>
    /// 验证未登记原生 <c>Configure</c> 时冻结选项按 <c>AddFurion</c> 配置生效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task FrozenOptions_WithoutNativeConfigure_KeepBrainValue(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion(options => options.PluginHost.StartupTimeout = TimeSpan.FromSeconds(42));
        using var app = builder.Build();

        var value = app.Services.GetRequiredService<IOptions<FurionPluginHostOptions>>().Value;

        await Assert.That(value.StartupTimeout).IsEqualTo(TimeSpan.FromSeconds(42));
    }
}
