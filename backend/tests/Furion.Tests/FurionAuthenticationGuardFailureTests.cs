// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Web.Authentication;

namespace Furion.Tests;

/// <summary>
/// 认证入口守门失败的映射测试
/// </summary>
/// <remarks>
/// 提供方抛平台业务异常时要保留业务码，不能一律说成提供方崩溃。
/// </remarks>
public sealed class FurionAuthenticationGuardFailureTests
{
    /// <summary>
    /// 验证平台业务异常保留自身业务码
    /// </summary>
    [Test]
    public async Task ResolveGuardFailure_BusinessException_KeepsBusinessCode()
    {
        var outcome = new FurionPluginGuardOutcome(FurionPluginGuardStatus.Faulted, FurionPluginOperationException.IdReserved(), TimeSpan.Zero);

        var (statusCode, code) = FurionAuthenticationEntry.ResolveGuardFailure(outcome, 401, FurionAuthenticationErrorCodes.InvalidCredentials);

        await Assert.That(statusCode).IsEqualTo(400);
        await Assert.That(code).IsEqualTo("plugin.id_reserved");
    }

    /// <summary>
    /// 验证插件业务异常按提供方插件标识补全错误码
    /// </summary>
    /// <remarks>
    /// 插件只写业务短码，大脑边界拼成插件标识加短码。
    /// 客户端按稳定全码判断。
    /// </remarks>
    [Test]
    public async Task ResolveGuardFailure_PluginBusinessException_UsesFullPluginCode()
    {
        var outcome = new FurionPluginGuardOutcome(FurionPluginGuardStatus.Faulted, new PluginBusinessException(), TimeSpan.Zero);

        var (statusCode, code) = FurionAuthenticationEntry.ResolveGuardFailure(outcome, 401, FurionAuthenticationErrorCodes.InvalidCredentials, "demo");

        await Assert.That(statusCode).IsEqualTo(400);
        await Assert.That(code).IsEqualTo("demo.user.claims_exceeded")
            .Because("an exception raised by a plugin must be reported with the full plugin-scoped code");
    }

    /// <summary>
    /// 插件业务异常，只写业务短码
    /// </summary>
    private sealed class PluginBusinessException() : FurionException("user.claims_exceeded", "claims exceeded");

    /// <summary>
    /// 验证非业务异常按提供方故障回写
    /// </summary>
    [Test]
    public async Task ResolveGuardFailure_UnhandledException_ReportsProviderFaulted()
    {
        var outcome = new FurionPluginGuardOutcome(FurionPluginGuardStatus.Faulted, new InvalidOperationException("boom"), TimeSpan.Zero);

        var (statusCode, code) = FurionAuthenticationEntry.ResolveGuardFailure(outcome, 401, FurionAuthenticationErrorCodes.InvalidCredentials);

        await Assert.That(statusCode).IsEqualTo(502);
        await Assert.That(code).IsEqualTo(FurionAuthenticationErrorCodes.ProviderFaulted);
    }

    /// <summary>
    /// 验证超时按网关超时回写
    /// </summary>
    [Test]
    public async Task ResolveGuardFailure_Timeout_ReportsGatewayTimeout()
    {
        var outcome = new FurionPluginGuardOutcome(FurionPluginGuardStatus.TimedOut, null, TimeSpan.FromSeconds(5));

        var (statusCode, code) = FurionAuthenticationEntry.ResolveGuardFailure(outcome, 401, FurionAuthenticationErrorCodes.InvalidCredentials);

        await Assert.That(statusCode).IsEqualTo(504);
        await Assert.That(code).IsEqualTo(FurionDefaults.WatchdogTimeoutCode);
    }
}
