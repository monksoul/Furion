// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 激活期完整性校验开关的测试
/// </summary>
/// <remarks>
/// 安装当次落盘的副本已按包内哈希表登记，激活不再重算磁盘哈希。
/// 启用、重载与启动激活仍比对磁盘文件。
/// </remarks>
public sealed class FurionPluginActivationIntegrityTests
{
    /// <summary>
    /// 验证比对磁盘哈希时篡改文件导致激活失败
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActivateAsync_TamperedFile_VerifyIntegrity_Fails(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext();
        var installPath = await PrepareTamperedInstallAsync(context, cancellationToken);

        var result = await new FurionPluginActivationService(context.Registry, context.Bus, NullLogger.Instance)
            .ActivateAsync(CreateRecord(installPath), cancellationToken);

        await Assert.That(result.State).IsEqualTo(FurionPluginState.Failed);
    }

    /// <summary>
    /// 验证不比对磁盘哈希时篡改文件仍激活成功
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActivateAsync_TamperedFile_SkipVerifyIntegrity_Succeeds(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext();
        var installPath = await PrepareTamperedInstallAsync(context, cancellationToken);

        var result = await new FurionPluginActivationService(context.Registry, context.Bus, NullLogger.Instance)
            .ActivateAsync(CreateRecord(installPath), cancellationToken, verifyIntegrity: false);

        await Assert.That(result.State).IsEqualTo(FurionPluginState.Enabled);
    }

    /// <summary>
    /// 验证哈希表缺失时放行开关不生效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActivateAsync_MissingTable_SkipVerifyIntegrity_Fails(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext();
        var installPath = context.Storage.GetInstallPath("demo");
        Directory.CreateDirectory(installPath);
        await File.WriteAllTextAsync(Path.Combine(installPath, FurionDefaults.ManifestFileName), "{}", cancellationToken);

        var result = await new FurionPluginActivationService(context.Registry, context.Bus, NullLogger.Instance)
            .ActivateAsync(CreateRecord(installPath), cancellationToken, verifyIntegrity: false);

        await Assert.That(result.State).IsEqualTo(FurionPluginState.Failed);
    }

    /// <summary>
    /// 落盘安装目录并在登记哈希表后篡改清单
    /// </summary>
    /// <param name="context">注册中心测试上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>安装目录</returns>
    private static async Task<string> PrepareTamperedInstallAsync(RegistryTestContext context,
        CancellationToken cancellationToken)
    {
        var installPath = context.Storage.GetInstallPath("demo");
        Directory.CreateDirectory(installPath);
        var manifestPath = Path.Combine(installPath, FurionDefaults.ManifestFileName);
        await File.WriteAllTextAsync(manifestPath, "{}", cancellationToken);
        await FurionPackageIntegrity.WriteFromDirectoryAsync(installPath, "demo", context.Options,
            new TestHelpers.FakeEnvironment(context.TempDirectory), cancellationToken);
        await File.WriteAllTextAsync(manifestPath, """{"tampered":true}""", cancellationToken);
        return installPath;
    }

    /// <summary>
    /// 构造前端形态的插件记录
    /// </summary>
    /// <param name="installPath">安装目录</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord CreateRecord(string installPath) => new()
    {
        PluginId = "demo",
        Manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "Demo",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend
        },
        State = FurionPluginState.Enabled,
        InstallPath = installPath,
        InstalledAtUtc = DateTimeOffset.UnixEpoch
    };
}
