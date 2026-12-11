// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tool.Tests;

/// <summary>
/// 管理面连接选项语法一致性的测试
/// </summary>
/// <remarks>
/// 插件管理、重启与诊断三条 HTTP 命令必须共用同一套连接语法。
/// 变异为某个命令不再共享语法时本用例必须变红。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证全部 HTTP 子命令共享同一套连接选项语法
    /// </summary>
    /// <remarks>
    /// 同一组非法连接参数在每条命令上必须给出同一错误码、同一文案与用法退出码 2。
    /// 同一组合法参数在每条命令上必须解析出同一管理面基址并发出同一路径的请求。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ConnectionOptions_AllHttpCommands_ShareGrammar(CancellationToken cancellationToken)
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

        var commands = new (string Name, string[] Prefix, Func<string[], Task<int>> Run)[]
        {
            ("install", ["probe.fpkg"], PluginCommand.RunInstallAsync),
            ("upgrade", ["probe.fpkg"], PluginCommand.RunUpgradeAsync),
            ("uninstall", ["probe-plugin"], PluginCommand.RunUninstallAsync),
            ("enable", ["probe-plugin"], PluginCommand.RunEnableAsync),
            ("disable", ["probe-plugin"], PluginCommand.RunDisableAsync),
            ("reload", ["probe-plugin"], PluginCommand.RunReloadAsync),
            ("restart", [], RestartCommand.RunAsync),
            ("diagnose", [], DiagnoseCommand.RunAsync)
        };

        var sharedFailures = new (string Name, string[] Arguments, string Message)[]
        {
            ("http-missing-value", ["--http"], "Missing value for --http."),
            ("http-not-absolute", ["--http", "127.0.0.1:5182/furion"], "The --http value must be an absolute http:// or https:// URL."),
            ("http-wrong-scheme", ["--http", "ftp://127.0.0.1:5182/furion"], "The --http value must be an absolute http:// or https:// URL."),
            ("token-missing-value", ["--token"], "Missing value for --token.")
        };

        foreach (var failure in sharedFailures)
        {
            string? sharedMessage = null;
            foreach (var command in commands)
            {
                var (exitCode, error) = await RunCapturingErrorAsync(() => command.Run([.. command.Prefix, .. failure.Arguments]));
                await Assert.That(exitCode).IsEqualTo(CliExitCodes.UsageError)
                    .Because($"{command.Name} must reject '{failure.Name}' as a usage error.");
                var parsed = ParseFailure(error);
                await Assert.That(parsed.Code).IsEqualTo(CliErrorCodes.Usage)
                    .Because($"{command.Name} must report cli.usage for '{failure.Name}'.");
                await Assert.That(parsed.Message).IsEqualTo(failure.Message)
                    .Because($"{command.Name} must share the connection grammar message for '{failure.Name}'.");
                sharedMessage ??= parsed.Message;
                await Assert.That(parsed.Message).IsEqualTo(sharedMessage)
                    .Because($"all HTTP commands must share the same connection grammar, but {command.Name} drifted for '{failure.Name}'.");
            }
        }

        var timeoutCommands = commands.Where(static command => command.Name is not "diagnose").ToArray();
        var timeoutFailures = new[]
        {
            "Missing or invalid value for --timeout; use a positive number of seconds."
        }.SelectMany(static message => new (string Name, string[] Arguments, string Message)[]
        {
            ("timeout-missing-value", ["--timeout"], message),
            ("timeout-zero", ["--timeout", "0"], message),
            ("timeout-negative", ["--timeout", "-1"], message),
            ("timeout-not-number", ["--timeout", "soon"], message)
        });

        foreach (var failure in timeoutFailures)
        {
            string? sharedMessage = null;
            foreach (var command in timeoutCommands)
            {
                var (exitCode, error) = await RunCapturingErrorAsync(() => command.Run([.. command.Prefix, .. failure.Arguments]));
                await Assert.That(exitCode).IsEqualTo(CliExitCodes.UsageError)
                    .Because($"{command.Name} must reject '{failure.Name}' as a usage error.");
                var parsed = ParseFailure(error);
                await Assert.That(parsed.Code).IsEqualTo(CliErrorCodes.Usage)
                    .Because($"{command.Name} must report cli.usage for '{failure.Name}'.");
                await Assert.That(parsed.Message).IsEqualTo(failure.Message)
                    .Because($"{command.Name} must share the --timeout grammar for '{failure.Name}'.");
                sharedMessage ??= parsed.Message;
                await Assert.That(parsed.Message).IsEqualTo(sharedMessage)
                    .Because($"all timeout-capable commands must share the same grammar, but {command.Name} drifted for '{failure.Name}'.");
            }
        }

        var (diagnoseExit, diagnoseError) = await RunCapturingErrorAsync(() => DiagnoseCommand.RunAsync(["--timeout", "10"]));
        await Assert.That(diagnoseExit).IsEqualTo(CliExitCodes.UsageError)
            .Because("diagnose did not accept --timeout before the unification and must keep rejecting it.");
        await Assert.That(ParseFailure(diagnoseError).Message).IsEqualTo("Unknown argument: --timeout");

        var options = CliConnectionOptions.Create();
        var grammar = new[] { "--http", "http://127.0.0.1:5182/furion/", "--token", "shared-token", "--timeout", "30" };
        for (var index = 0; index < grammar.Length; index++)
        {
            var handled = CliConnectionOptions.TryParseOption(grammar, ref index, options, allowTimeout: true, out var error);
            await Assert.That(handled).IsTrue().Because($"the shared option parser must consume '{grammar[index]}'.");
            await Assert.That(error is null).IsTrue().Because($"the shared option parser must accept '{grammar[index]}'.");
        }

        await Assert.That(options.HttpBase).IsEqualTo("http://127.0.0.1:5182/furion");
        await Assert.That(options.Token).IsEqualTo("shared-token");
        await Assert.That(options.TokenFromCommandLine).IsTrue();
        await Assert.That(options.TimeoutSeconds).IsEqualTo(30);

        var packagePath = Path.Combine(Path.GetTempPath(), "furion-cli-grammar-" + Guid.NewGuid().ToString("N") + ".fpkg");
        await File.WriteAllBytesAsync(packagePath, [0x1, 0x2, 0x3], cancellationToken);
        try
        {
            var endToEnd = new (string Name, string[] Prefix, int Status, string Body, Func<string[], Task<int>> Run, string Method, string Path)[]
            {
                ("install", [packagePath], 200, """{"plugins":["demo"]}""", PluginCommand.RunInstallAsync, "POST", "/plugins"),
                ("upgrade", [packagePath], 200, """{"plugins":["demo"]}""", PluginCommand.RunUpgradeAsync, "POST", "/plugins/upgrade"),
                ("uninstall", ["demo"], 200, """{"plugins":[]}""", PluginCommand.RunUninstallAsync, "DELETE", "/plugins/demo"),
                ("enable", ["demo"], 200, """{"plugins":["demo"]}""", PluginCommand.RunEnableAsync, "POST", "/plugins/demo/enable"),
                ("disable", ["demo"], 200, """{"plugins":[]}""", PluginCommand.RunDisableAsync, "POST", "/plugins/demo/disable"),
                ("reload", ["demo"], 200, """{"plugins":["demo"]}""", PluginCommand.RunReloadAsync, "POST", "/plugins/demo/reload"),
                ("restart", [], 202, "accepted", RestartCommand.RunAsync, "POST", "/host/restart"),
                ("diagnose", ["--http-only"], 200, "[]", DiagnoseCommand.RunAsync, "GET", "/plugins/residue")
            };

            foreach (var command in endToEnd)
            {
                using var server = FakeServer.Start(command.Status, command.Body);
                var exitCode = await command.Run([.. command.Prefix, "--http", server.BaseUrl + "/", "--token", "shared-token"]);
                await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success)
                    .Because($"{command.Name} must accept the same normalized --http value and bearer token.");
                await Assert.That(server.LastMethod).IsEqualTo(command.Method);
                await Assert.That(server.LastPath).IsEqualTo(command.Path)
                    .Because($"{command.Name} must resolve the endpoint from the shared parser without a doubled slash.");
                await Assert.That(server.LastAuthorization).IsEqualTo("Bearer shared-token");
                await Assert.That(server.Paths).IsNotEmpty();
                await Assert.That(server.Paths.All(static path => path.StartsWith('/') && !path.StartsWith("//"))).IsTrue()
                    .Because($"{command.Name} must always resolve endpoints under the base URL with a single leading slash.");
            }
        }
        finally
        {
            File.Delete(packagePath);
        }
    }
}
