// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Tests.ModuleFixtures;

namespace Furion.Tests;

/// <summary>
/// 大脑装配入口的失败原子性测试
/// </summary>
/// <remarks>
/// 服务期失败不得留下半装配的服务登记，应用期失败不得提前置幂等标记。
/// </remarks>
public sealed class FurionApplicationBuilderFailureTests
{
    /// <summary>
    /// 验证服务期装配抛错后不留下半装配登记
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AddFurion_WhenModuleAssemblyThrows_LeavesNoPartialRegistrations(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = ["--" + ModuleFixtureKeys.FailModule + "=" + nameof(ThrowingModule)]
        });
        var fixtureAssembly = typeof(ThrowingModule).Assembly.GetName().Name!;
        var before = builder.Services.Count;

        var exception = CaptureModuleException(() => builder.AddFurion(options => options.Modules.Assemblies = [fixtureAssembly]));

        await Assert.That(exception).IsNotNull();
        await Assert.That(exception!.Code).IsEqualTo("module.failed");
        await Assert.That(builder.Services.Count).IsEqualTo(before)
            .Because("a failed service phase must truncate the registrations it appended.");
        await Assert.That(builder.Services.Any(static descriptor => descriptor.ServiceType == typeof(FurionBrainMarker))).IsFalse();
    }

    /// <summary>
    /// 验证应用期装配抛错后重试仍会尝试装配而不是被静默跳过
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UseFurion_WhenAppPhaseThrows_RetryReExecutesAndThrowsAgain(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = ["--" + ModuleFixtureKeys.FailModule + "=" + nameof(ThrowingAppModule)]
        });
        var fixtureAssembly = typeof(ThrowingAppModule).Assembly.GetName().Name!;
        builder.AddFurion(options => options.Modules.Assemblies = [fixtureAssembly]);
        using var app = builder.Build();

        var firstFailure = CaptureModuleException(() => app.UseFurion());
        await Assert.That(firstFailure).IsNotNull();
        var properties = ((IApplicationBuilder)app).Properties;
        await Assert.That(properties.ContainsKey(FurionApplicationBuilderExtensions.UseFurionMarkerPropertyKey)).IsFalse()
            .Because("a failed app phase must not set the idempotency marker.");

        var secondFailure = CaptureModuleException(() => app.UseFurion());
        await Assert.That(secondFailure).IsNotNull()
            .Because("retrying a failing app phase must execute it again instead of reporting success with an empty plan.");
        await Assert.That(properties.ContainsKey(FurionApplicationBuilderExtensions.UseFurionMarkerPropertyKey)).IsFalse()
            .Because("a failed retry must not set the idempotency marker.");
    }

    /// <summary>
    /// 验证应用期失败后重试实际重新执行模块
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UseFurion_WhenAppPhaseThrows_RetryReExecutesModules(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        ThrowingOnceAppModule.ResetConfigureAppCalls();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = ["--" + ModuleFixtureKeys.FailModule + "=" + nameof(ThrowingOnceAppModule)]
        });
        var fixtureAssembly = typeof(ThrowingOnceAppModule).Assembly.GetName().Name!;
        builder.AddFurion(options => options.Modules.Assemblies = [fixtureAssembly]);
        using var app = builder.Build();
        var properties = ((IApplicationBuilder)app).Properties;

        var firstFailure = CaptureModuleException(() => app.UseFurion());
        await Assert.That(firstFailure).IsNotNull();
        await Assert.That(ThrowingOnceAppModule.ConfigureAppCalls).IsEqualTo(1);
        await Assert.That(properties.ContainsKey(FurionApplicationBuilderExtensions.UseFurionMarkerPropertyKey)).IsFalse();

        var secondFailure = CaptureModuleException(() => app.UseFurion());

        await Assert.That(secondFailure).IsNull();
        await Assert.That(ThrowingOnceAppModule.ConfigureAppCalls).IsEqualTo(2)
            .Because("a retry must execute the app-phase modules again instead of iterating an empty released plan");
        await Assert.That(properties.ContainsKey(FurionApplicationBuilderExtensions.UseFurionMarkerPropertyKey)).IsTrue();
    }

    /// <summary>
    /// 验证未注册大脑时 UseFurion 报出可读错误
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UseFurion_WithoutAddFurion_FailsReadably(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var builder = WebApplication.CreateBuilder();
        using var app = builder.Build();

        var exception = (await Assert.That(() => app.UseFurion()).ThrowsExactly<InvalidOperationException>())!;

        await Assert.That(exception.Message).Contains("AddFurion")
            .Because("a host that forgot AddFurion must get an actionable message instead of a raw DI resolution error");
    }

    /// <summary>
    /// 验证装配计划释放时释放可释放模块实例
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UseFurion_WhenAppPhaseCompletes_DisposesDisposableModules(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        DisposableAppModule.ResetDisposed();
        var builder = WebApplication.CreateBuilder();
        var fixtureAssembly = typeof(DisposableAppModule).Assembly.GetName().Name!;
        builder.AddFurion(options => options.Modules.Assemblies = [fixtureAssembly]);
        using var app = builder.Build();

        app.UseFurion();

        await Assert.That(DisposableAppModule.Disposed).IsTrue()
            .Because("module instances created for the app phase must be disposed when the assembly plan is released");
    }

    /// <summary>
    /// 执行装配动作并捕获模块异常
    /// </summary>
    /// <param name="action">装配动作</param>
    /// <returns>捕获的模块异常，未抛出时为空</returns>
    private static FurionModuleException? CaptureModuleException(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (FurionModuleException exception)
        {
            return exception;
        }
    }
}
