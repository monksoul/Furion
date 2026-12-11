// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Diagnose;
using System.Text.Json;

namespace Furion.Tool.Tests;

/// <summary>
/// 宿主拒绝信息与令牌提示的契约测试
/// </summary>
/// <remarks>
/// 校验 detail/traceId/details/state 透传、建议命令可解析与明文警告。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证宿主拒绝细节进入 JSON 错误对象
    /// </summary>
    [Test]
    public async Task HostRejection_SurfacesDetailAndTraceId()
    {
        var details = ToolManagementClient.ReadHostErrorDetails(
            "{\"code\":\"plugin.trust_unsigned\",\"detail\":\"the package is unsigned\",\"traceId\":\"trace-42\",\"state\":\"pending\",\"details\":{\"pluginId\":\"demo\"}}");

        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var original = Console.Error;
        using var writer = new StringWriter();
        Console.SetError(writer);
        try
        {
            CliOutput.WriteFailure("install", new CliFailure(
                "plugin.trust_unsigned", "The host refused the install request.", null,
                Detail: details.Detail, TraceId: details.TraceId, State: details.State, Details: details.Details));
        }
        finally
        {
            Console.SetError(original);
        }

        using var document = JsonDocument.Parse(writer.ToString());
        var error = document.RootElement.GetProperty("error");
        await Assert.That(error.GetProperty("detail").GetString()).IsEqualTo("the package is unsigned");
        await Assert.That(error.GetProperty("traceId").GetString()).IsEqualTo("trace-42");
        await Assert.That(error.GetProperty("state").GetString()).IsEqualTo("pending");
        await Assert.That(error.GetProperty("details").GetProperty("pluginId").GetString()).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证每条建议命令不含令牌字面量且子命令合法
    /// </summary>
    [Test]
    public async Task EverySuggestedCommand_ParsesWithSubcommandParser()
    {
        var codes = new[]
        {
            FurionDefaults.PluginDowngradeDeniedCode,
            FurionDefaults.PluginTrustUnsignedCode,
            FurionDefaults.PluginIdReservedCode,
            FurionDefaults.PluginSystemProtectedCode
        };

        foreach (var code in codes)
        {
            var (_, command) = PluginCommand.ResolveHostRejectionRemediation(code, "install");
            await Assert.That(command).IsNotNull();
            var parts = command!.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            await Assert.That(parts[0]).IsEqualTo("furion");
            await Assert.That(new[] { "install", "upgrade", "uninstall" }).Contains(parts[1]);
            await Assert.That(command).DoesNotContain("--token");
            await Assert.That(command).DoesNotContain("--id");
        }

        var (_, fallback) = PluginCommand.ResolveHostRejectionRemediation("unknown.code", "install");
        await Assert.That(fallback).IsNull();
    }

    /// <summary>
    /// 验证非回环明文 HTTP 携带令牌时打印警告
    /// </summary>
    [Test]
    public async Task CleartextNonLoopbackToken_Warns()
    {
        var options = new CliConnectionOptions();
        var index = 0;
        _ = CliConnectionOptions.TryParseOption(["--http", "http://10.1.2.3:8080"], ref index, options, false, out _);
        index = 0;
        _ = CliConnectionOptions.TryParseOption(["--token", "secret-token"], ref index, options, false, out _);

        var original = Console.Error;
        using var writer = new StringWriter();
        Console.SetError(writer);
        try
        {
            await options.WarnIfTokenFromCommandLineAsync();
        }
        finally
        {
            Console.SetError(original);
        }

        var text = writer.ToString();
        await Assert.That(text).Contains(CliConnectionOptions.CleartextTokenWarning);
        await Assert.That(text).Contains(CliConnectionOptions.TokenExposureWarning);
    }
}
