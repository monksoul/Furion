// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json;

namespace Furion.Tool.Tests;

/// <summary>
/// 命令行建议命令可执行性测试
/// </summary>
/// <remarks>
/// 宿主拒绝后给出的 <c>remediationCommand</c> 必须来自顶层子命令清单。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证宿主拒绝码给出的命令首词都在子命令清单内
    /// </summary>
    [Test]
    public async Task RemediationCommands_StartWithKnownSubcommand()
    {
        var codes = new[]
        {
            FurionDefaults.PluginDowngradeDeniedCode,
            FurionDefaults.PluginTrustUnsignedCode,
            FurionDefaults.PluginIdReservedCode,
            FurionDefaults.PluginSystemProtectedCode
        };
        var known = new HashSet<string>(CliCommands.Names, StringComparer.Ordinal);
        var failures = new List<string>();

        foreach (var code in codes)
        {
            var (_, command) = PluginCommand.ResolveHostRejectionRemediation(code, "install");
            if (command is null)
            {
                failures.Add($"{code}: no remediation command is registered.");
                continue;
            }

            var tokens = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length < 2 || tokens[0] != "furion" || !known.Contains(tokens[1]))
            {
                failures.Add($"{code}: '{command}' does not start with a known subcommand.");
            }
        }

        var (_, unknown) = PluginCommand.ResolveHostRejectionRemediation("plugin.unknown_code", "install");

        await Assert.That(failures).IsEmpty().Because(string.Join(Environment.NewLine, failures));
        await Assert.That(unknown).IsNull()
            .Because("an unregistered rejection code must fall back to log inspection instead of inventing a command.");
    }

    /// <summary>
    /// 验证系统插件拒绝时建议命令与当前子命令一致
    /// </summary>
    /// <param name="subcommand">当前插件子命令</param>
    [Test]
    [Arguments("install")]
    [Arguments("upgrade")]
    [Arguments("uninstall")]
    [Arguments("enable")]
    [Arguments("disable")]
    [Arguments("reload")]
    public async Task PluginCommand_SystemProtectedRejection_SuggestsMatchingSubcommand(string subcommand)
    {
        var (remediation, command) = PluginCommand.ResolveHostRejectionRemediation(FurionDefaults.PluginSystemProtectedCode, subcommand);

        await Assert.That(command).IsNotNull();
        var tokens = command!.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        await Assert.That(tokens.Length).IsGreaterThanOrEqualTo(2);
        await Assert.That(tokens[0]).IsEqualTo("furion");
        await Assert.That(tokens[1]).IsEqualTo(subcommand)
            .Because("the remediation must match the rejected subcommand instead of always suggesting uninstall");
        if (subcommand == "enable")
        {
            await Assert.That(command).DoesNotContain("--confirm-system")
                .Because("the enable command does not accept the confirm-system option");
            await Assert.That(command).Contains("<plugin-id>");
            await Assert.That(remediation).DoesNotContain("--confirm-system")
                .Because("the remediation text must not ask for an option the enable command rejects");
        }
    }

    /// <summary>
    /// 验证宿主拒绝未签名包时失败信封给出的命令可直接执行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_UnsignedDenied_CarriesRunnableRemediationCommand(CancellationToken cancellationToken)
    {
        var packagePath = Path.Combine(Path.GetTempPath(), "furion-cli-h14-" + Guid.NewGuid().ToString("N") + ".fpkg");
        await File.WriteAllBytesAsync(packagePath, [0x1, 0x2, 0x3], cancellationToken);
        try
        {
            using var server = FakeServer.Start(400, """{"code":"plugin.trust_unsigned","message":"unsigned"}""");
            CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

            var (exitCode, error) = await RunCapturingErrorAsync(() =>
                PluginCommand.RunInstallAsync([packagePath, "--http", server.BaseUrl]));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.HostRejected);
            using var document = JsonDocument.Parse(error);
            var command = document.RootElement.GetProperty("error").GetProperty("remediationCommand").GetString();
            await Assert.That(command).StartsWith("furion install ");
            await Assert.That(command).DoesNotContain("furion plugin");
            await Assert.That(command).Contains("--allow-unsigned");
        }
        finally
        {
            File.Delete(packagePath);
        }
    }
}
