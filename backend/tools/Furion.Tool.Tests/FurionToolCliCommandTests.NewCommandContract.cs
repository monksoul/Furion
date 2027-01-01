// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tool.Tests;

/// <summary>
/// new 子命令校验与管理面提示的契约测试
/// </summary>
/// <remarks>
/// 形状与视图组合必须在调用 dotnet 前拒绝，旧模板版本必须给出警告判断，提示必须展开示例基址。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证 process 形状不接受服务端视图
    /// </summary>
    [Test]
    public async Task ProcessShapeWithViews_Rejected()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var (exitCode, error) = await RunCapturingErrorAsync(
            () => NewCommand.RunAsync(["--shape", "process", "--views", "Razor", "Acme.Plugin"]));

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.UsageError);
        var failure = ParseFailure(error);
        await Assert.That(failure.Code).IsEqualTo(CliErrorCodes.Usage);
        await Assert.That(failure.Message).Contains("process");
    }

    /// <summary>
    /// 验证已安装模板版本低于本地包时判定为旧版本
    /// </summary>
    [Test]
    public async Task StaleTemplateVersion_Warns()
    {
        await Assert.That(NewCommand.IsTemplateVersionOlder("5.9.0", "6.0.0")).IsTrue();
        await Assert.That(NewCommand.IsTemplateVersionOlder("6.0.0", "6.0.0")).IsFalse();
        await Assert.That(NewCommand.IsTemplateVersionOlder("6.0.1", "6.0.0")).IsFalse();
        await Assert.That(NewCommand.IsTemplateVersionOlder(null, "6.0.0")).IsFalse();
        await Assert.That(NewCommand.IsTemplateVersionOlder("6.0.0-preview.41", "6.0.0-preview.42")).IsTrue();
        await Assert.That(NewCommand.IsTemplateVersionOlder("6.0.0-preview.42", "6.0.0")).IsTrue();
        await Assert.That(NewCommand.IsTemplateVersionOlder("6.0.0", "6.0.0-preview.42")).IsFalse();
        await Assert.That(NewCommand.ParseInstalledTemplateVersion("   Package version: 6.0.0-preview.42\n"))
            .IsEqualTo("6.0.0-preview.42");
        await Assert.That(NewCommand.ParseInstalledTemplateVersion("no version line")).IsNull();
    }

    /// <summary>
    /// 验证管理面提示展开示例基址而不是打印常量名
    /// </summary>
    [Test]
    public async Task ManagementHints_RenderExampleBaseUrl()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var server = FakeServer.Start(404, "{}");
        var (exitCode, error) = await RunCapturingErrorAsync(
            () => RestartCommand.RunAsync(["--http", server.BaseUrl]));

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.InternalError);
        var failure = ParseFailure(error);
        await Assert.That(failure.Code).IsEqualTo(CliErrorCodes.ManagementEndpointMissing);
        await Assert.That(failure.Remediation).Contains("http://127.0.0.1:");
        await Assert.That(failure.Remediation).DoesNotContain("FurionManagementDefaults");
    }
}
