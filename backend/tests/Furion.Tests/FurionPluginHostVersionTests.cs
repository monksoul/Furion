// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件目标平台兼容判定测试
/// </summary>
/// <remarks>
/// 覆盖平台声明解析与宿主大版本比对。
/// 覆盖安装期拒绝路径与冻结错误码。
/// </remarks>
public sealed class FurionPluginHostVersionTests
{
    /// <summary>
    /// 验证宿主平台大版本取自平台程序集版本
    /// </summary>
    [Test]
    public async Task HostMajorVersion_ComesFromPlatformAssembly()
    {
        await Assert.That(FurionPluginHostVersion.HostMajorVersion).IsEqualTo(typeof(FurionPluginHostVersion).Assembly.GetName().Version!.Major);
        await Assert.That(FurionPluginHostVersion.HostMajorVersion > 0).IsTrue();
    }

    /// <summary>
    /// 验证合法平台声明解析出主版本
    /// </summary>
    /// <param name="platform">平台标识</param>
    /// <param name="expected">期望值</param>
    [Test]
    [Arguments("6", 6)]
    [Arguments("6.0", 6)]
    [Arguments(" 7 ", 7)]
    [Arguments("10.1", 10)]
    public async Task TryParse_Valid_ReturnsMajor(string platform, int expected)
    {
        await Assert.That(FurionPluginHostVersion.TryParse(platform, out var majorVersion)).IsTrue();
        await Assert.That(majorVersion).IsEqualTo(expected);
    }

    /// <summary>
    /// 验证非法平台声明一律拒绝
    /// </summary>
    /// <param name="platform">平台标识</param>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("v6")]
    [Arguments("6.0.1")]
    [Arguments("6.")]
    [Arguments(".6")]
    [Arguments("6..0")]
    [Arguments("99999999999999999999")]
    public async Task TryParse_Invalid_ReturnsFalse(string? platform)
    {
        await Assert.That(FurionPluginHostVersion.TryParse(platform, out var majorVersion)).IsFalse();
        await Assert.That(majorVersion).IsEqualTo(0);
    }

    /// <summary>
    /// 验证缺省即未声明一律放行
    /// </summary>
    [Test]
    public async Task IsCompatible_Missing_ReturnsTrue() => await Assert.That(FurionPluginHostVersion.IsCompatible(null)).IsTrue();

    /// <summary>
    /// 验证一致大版本放行
    /// </summary>
    [Test]
    public async Task IsCompatible_SameMajor_ReturnsTrue() => await Assert.That(FurionPluginHostVersion.IsCompatible(FurionPluginHostVersion.HostMajorVersion.ToString())).IsTrue();

    /// <summary>
    /// 验证高于宿主的大版本拒绝
    /// </summary>
    [Test]
    public async Task IsCompatible_HigherMajor_ReturnsFalse() => await Assert.That(FurionPluginHostVersion.IsCompatible((FurionPluginHostVersion.HostMajorVersion + 1).ToString())).IsFalse();

    /// <summary>
    /// 验证声明低于宿主大版本时放行
    /// </summary>
    [Test]
    public async Task IsCompatible_LowerMajor_ReturnsTrue()
    {
        var lower = (FurionPluginHostVersion.HostMajorVersion - 1).ToString();

        await Assert.That(FurionPluginHostVersion.IsCompatible(lower)).IsTrue();
        FurionPluginHostVersion.EnsureCompatible("demo", lower);
    }

    /// <summary>
    /// 验证非法声明按不兼容处理
    /// </summary>
    [Test]
    public async Task IsCompatible_Invalid_ReturnsFalse() => await Assert.That(FurionPluginHostVersion.IsCompatible("v6")).IsFalse();

    /// <summary>
    /// 验证兼容声明通过守门
    /// </summary>
    [Test]
    public async Task EnsureCompatible_Compatible_Passes()
        => await Assert.That(() => FurionPluginHostVersion.EnsureCompatible("demo", FurionPluginHostVersion.HostMajorVersion.ToString())).ThrowsNothing();

    /// <summary>
    /// 验证不兼容声明抛出平台异常
    /// </summary>
    [Test]
    public async Task EnsureCompatible_Incompatible_Throws()
    {
        var newer = (FurionPluginHostVersion.HostMajorVersion + 1).ToString();
        var exception = (await Assert.That(() => FurionPluginHostVersion.EnsureCompatible("demo", newer)).ThrowsExactly<FurionPluginVersionException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.furion_version_incompatible");
        await Assert.That(exception.Code).IsEqualTo(FurionPluginVersionException.IncompatibleCode);
        await Assert.That(exception.Message).Contains("demo");
        await Assert.That(exception.Message).Contains(newer);
    }

    /// <summary>
    /// 验证目标框架不兼容异常携带冻结错误码
    /// </summary>
    [Test]
    public async Task RuntimeIncompatible_CarriesFrozenCode()
    {
        var exception = FurionPluginVersionException.RuntimeIncompatible("demo", ["net11.0"], "net11.0");

        await Assert.That(exception.Code).IsEqualTo("plugin.target_framework_incompatible");
        await Assert.That(exception.Code).IsEqualTo(FurionPluginVersionException.RuntimeIncompatibleCode);
        await Assert.That(exception.Message).Contains("net11.0");
        await Assert.That(exception.Message).Contains("net11.0");
    }

    /// <summary>
    /// 验证宿主目标框架未知时的异常描述
    /// </summary>
    [Test]
    public async Task RuntimeIncompatible_UnknownHost_DescribesUnknown()
    {
        var exception = FurionPluginVersionException.RuntimeIncompatible("demo", ["net11.0"], null);

        await Assert.That(exception.Message).Contains("unknown");
    }

    /// <summary>
    /// 验证平台不一致的包被安装期拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_PlatformMismatch_Rejected(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = new FurionPluginManifest { Id = "demo", Name = "演示", Version = "1.0.0", Entry = "demo.dll", TargetFurionVersion = (FurionPluginHostVersion.HostMajorVersion + 1).ToString() };

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(TestHelpers.PackageWithManifest(manifest), null, cancellationToken)).ThrowsExactly<FurionPluginVersionException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.furion_version_incompatible");
        await Assert.That(testContext.Registry.Installed).IsEmpty();
    }

    /// <summary>
    /// 验证平台一致的包正常安装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_PlatformMatch_Accepted(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = new FurionPluginManifest { Id = "demo", Name = "演示", Version = "1.0.0", Entry = "demo.dll", TargetFurionVersion = FurionPluginHostVersion.HostMajorVersion.ToString() };

        var chain = await testContext.Registry.InstallAsync(TestHelpers.PackageWithManifest(manifest), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        await Assert.That((await Assert.That(chain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Enabled);
    }

    /// <summary>
    /// 验证旧包缺失平台声明照常安装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_MissingPlatform_Accepted(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();

        var chain = await testContext.Registry.InstallAsync(TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        await Assert.That((await Assert.That(chain).HasSingleItem())!.Manifest.TargetFurionVersion).IsNull();
    }

    /// <summary>
    /// 验证打包生成的平台声明往返存活
    /// </summary>
    [Test]
    public async Task Parse_PackagedManifest_KeepsPlatform()
    {
        var manifest = FurionPluginManifestParser.Parse(JsonSerializer.Serialize(new FurionPluginManifest { Id = "demo", Name = "演示", Version = "1.0.0", Entry = "demo.dll", TargetFurionVersion = "6" }));

        await Assert.That(manifest.TargetFurionVersion).IsEqualTo("6");
    }
}
