// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 卸载选项默认值与数据保留的测试
/// </summary>
/// <remarks>
/// 卸载默认保留插件数据，只有显式设置 <see cref="FurionUninstallOptions.RemoveData" /> 才级联删除数据目录。
/// </remarks>
public sealed class FurionUninstallOptionsTests
{
    /// <summary>
    /// 验证卸载选项默认不删除插件数据
    /// </summary>
    [Test]
    public async Task RemoveData_DefaultsToFalse()
    {
        var options = new FurionUninstallOptions();

        await Assert.That(options.RemoveData).IsFalse()
            .Because("uninstalling must keep plugin data unless deletion is requested explicitly");
        await Assert.That(options.AllowSystem).IsFalse();
        await Assert.That(options.Cascade).IsFalse();
    }

    /// <summary>
    /// 验证默认卸载保留插件数据目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UninstallAsync_DefaultOptions_KeepsDataDirectory(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        var dataDirectory = Path.Combine(testContext.TempDirectory, testContext.Options.PluginHost.DataDirectory, "demo");
        Directory.CreateDirectory(dataDirectory);

        await testContext.Registry.UninstallAsync("demo", null, cancellationToken);
        await testContext.Registry.DrainReclamationsAsync("demo", cancellationToken);

        await Assert.That(testContext.Registry.IsInstalled("demo")).IsFalse();
        await Assert.That(Directory.Exists(dataDirectory)).IsTrue()
            .Because("uninstall without RemoveData must keep the plugin data directory");
    }
}
