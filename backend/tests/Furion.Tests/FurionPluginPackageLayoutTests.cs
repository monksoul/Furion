// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件包布局判定测试
/// </summary>
/// <remarks>
/// 覆盖单目标平铺与多目标分层布局。
/// 覆盖层选择优先级、平铺回退与不可装载声明。
/// 安装期把入口落到命中的目标框架层。
/// </remarks>
public sealed class FurionPluginPackageLayoutTests : IDisposable
{
    /// <summary>
    /// 临时安装目录
    /// </summary>
    private readonly string _installPath = TestHelpers.CreateTempDirectory();

    /// <inheritdoc />
    public void Dispose() => TestHelpers.TryDeleteDirectory(_installPath, wait: true);

    /// <summary>
    /// 验证无入口声明时判定为空
    /// </summary>
    [Test]
    public async Task ResolveEntry_NoEntry_ReturnsNull() => await Assert.That(FurionPluginPackageLayout.ResolveEntry(Manifest(), _installPath, null)).IsNull();

    /// <summary>
    /// 验证未声明目标框架时保持平铺路径
    /// </summary>
    [Test]
    public async Task ResolveEntry_NoTargetFrameworks_KeepsFlatEntry()
    {
        WritePackageFile("Demo.dll");

        await Assert.That(FurionPluginPackageLayout.ResolveEntry(Manifest(), _installPath, "Demo.dll")).IsEqualTo("Demo.dll");
    }

    /// <summary>
    /// 验证宿主目标框架层优先命中
    /// </summary>
    [Test]
    public async Task ResolveEntry_HostLayerHit_ReturnsLayeredPath()
    {
        var host = HostTargetFramework();
        WritePackageFile("lib/" + host + "/Demo.dll");
        WritePackageFile("lib/netstandard2.0/Demo.dll");

        var entry = FurionPluginPackageLayout.ResolveEntry(Manifest(host, "netstandard2.0"), _installPath, "Demo.dll");

        await Assert.That(entry).IsEqualTo("lib/" + host + "/Demo.dll");
    }

    /// <summary>
    /// 验证入口解析按层次优先级与主版本选择
    /// </summary>
    /// <param name="firstFile">先写入的包内文件</param>
    /// <param name="secondFile">后写入的包内文件</param>
    /// <param name="firstTarget">清单首个目标框架</param>
    /// <param name="secondTarget">清单第二个目标框架</param>
    /// <param name="expected">期望的入口路径</param>
    [Test]
    [Arguments("lib/netstandard2.0/Demo.dll", "lib/net9.0/Demo.dll", "net9.0", "netstandard2.0", "lib/netstandard2.0/Demo.dll")]
    [Arguments("lib/net9.0/Demo.dll", "lib/net8.0/Demo.dll", "net8.0", "net9.0", "lib/net9.0/Demo.dll")]
    public async Task ResolveEntry_FollowsLayerAndVersionPriority(string firstFile, string secondFile, string firstTarget, string secondTarget, string expected)
    {
        WritePackageFile(firstFile);
        WritePackageFile(secondFile);

        var entry = FurionPluginPackageLayout.ResolveEntry(Manifest(firstTarget, secondTarget), _installPath, "Demo.dll");

        await Assert.That(entry).IsEqualTo(expected);
    }

    /// <summary>
    /// 验证层未命中时回退包根平铺
    /// </summary>
    [Test]
    public async Task ResolveEntry_LayerMiss_FallsBackToFlat()
    {
        WritePackageFile("Demo.dll");

        var entry = FurionPluginPackageLayout.ResolveEntry(Manifest(HostTargetFramework()), _installPath, "Demo.dll");

        await Assert.That(entry).IsEqualTo("Demo.dll");
    }

    /// <summary>
    /// 验证全部声明层都高于宿主时，包根平铺仍可回退
    /// </summary>
    [Test]
    public async Task ResolveEntry_AllLayersIncompatibleButFlatHit_FallsBackToFlat()
    {
        var future = "net" + (FurionPluginTargetFramework.GetMajorVersion(HostTargetFramework()) + 1) + ".0";
        WritePackageFile("Demo.dll");

        var entry = FurionPluginPackageLayout.ResolveEntry(Manifest(future), _installPath, "Demo.dll");

        await Assert.That(entry).IsEqualTo("Demo.dll");
    }

    /// <summary>
    /// 验证无可装载层时按冻结错误码拒绝
    /// </summary>
    [Test]
    public async Task ResolveEntry_NoCompatibleLayer_Throws()
    {
        var future = "net" + (FurionPluginTargetFramework.GetMajorVersion(HostTargetFramework()) + 1) + ".0";
        WritePackageFile("lib/" + future + "/Demo.dll");

        var exception = (await Assert.That(() => FurionPluginPackageLayout.ResolveEntry(Manifest(future), _installPath, "Demo.dll")).ThrowsExactly<FurionPluginVersionException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.target_framework_incompatible");
    }

    /// <summary>
    /// 验证层与平铺双缺时按冻结错误码拒绝
    /// </summary>
    [Test]
    public async Task ResolveEntry_MissingEverywhere_Throws()
    {
        var exception = (await Assert.That(() => FurionPluginPackageLayout.ResolveEntry(Manifest(HostTargetFramework()), _installPath, "Demo.dll")).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证空清单抛出参数空异常
    /// </summary>
    [Test]
    public async Task ResolveEntry_NullManifest_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => FurionPluginPackageLayout.ResolveEntry(null!, _installPath, "Demo.dll")).ThrowsExactly<ArgumentNullException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("manifest");
    }

    /// <summary>
    /// 验证安装期把入口落到宿主目标框架层
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_LayeredPackage_ResolvesLayeredEntry(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var host = HostTargetFramework();
        var manifest = new FurionPluginManifest { Id = "demo", Name = "演示", Version = "1.0.0", Entry = "Demo.dll", TargetFrameworks = [host] };

        var chain = await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(manifest)), ("lib/" + host + "/Demo.dll", "assembly-bytes")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.Entry).IsEqualTo("lib/" + host + "/Demo.dll");
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
    }

    /// <summary>
    /// 验证安装期平铺包入口保持原样
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_FlatPackage_KeepsFlatEntry(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = new FurionPluginManifest { Id = "demo", Name = "演示", Version = "1.0.0", Entry = "Demo.dll" };

        var chain = await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(manifest)), ("Demo.dll", "assembly-bytes")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.Entry).IsEqualTo("Demo.dll");
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
    }

    /// <summary>
    /// 验证安装期不可装载包被拒绝且不登记安装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_FutureTargetFramework_Rejected(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var future = "net" + (FurionPluginTargetFramework.GetMajorVersion(HostTargetFramework()) + 1) + ".0";
        var manifest = new FurionPluginManifest { Id = "demo", Name = "演示", Version = "1.0.0", Entry = "Demo.dll", TargetFrameworks = [future] };

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(manifest)), ("lib/" + future + "/Demo.dll", "assembly-bytes")), null, cancellationToken)).ThrowsExactly<FurionPluginVersionException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.target_framework_incompatible");
        await Assert.That(testContext.Registry.Installed).IsEmpty();
    }

    /// <summary>
    /// 解析宿主运行时目标框架目录名
    /// </summary>
    /// <returns>宿主目标框架目录名</returns>
    private static string HostTargetFramework() => FurionPluginTargetFramework.ResolveHostTargetFramework() ?? ("net" + Environment.Version.Major + ".0");

    /// <summary>
    /// 构建目标框架层清单
    /// </summary>
    /// <param name="targetFrameworks">目标框架目录名</param>
    /// <returns>插件清单</returns>
    private static FurionPluginManifest Manifest(params string[] targetFrameworks) => new()
    {
        Id = "demo",
        Name = "演示",
        Version = "1.0.0",
        TargetFrameworks = targetFrameworks
    };

    /// <summary>
    /// 在安装目录内写入包内文件
    /// </summary>
    /// <param name="relativePath">包内相对路径</param>
    private void WritePackageFile(string relativePath)
    {
        var target = Path.Combine(_installPath, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllText(target, "package-file");
    }
}
