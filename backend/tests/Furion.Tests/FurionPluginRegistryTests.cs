// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using Furion.Web.Endpoints;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Furion.Tests;

/// <summary>
/// 插件注册中心行为测试
/// </summary>
/// <remarks>
/// 覆盖安装、卸载、启用、停用、依赖解析、签名与完整性校验。
/// 部分用例写入进程级环境变量，必须与同源宿主测试串行，否则会互相干扰。
/// </remarks>
public sealed class FurionPluginRegistryTests
{
    /// <summary>
    /// 签名协议替身
    /// </summary>
    private static readonly FurionPackageSignatureProtocol s_signature = new();

    /// <summary>
    /// 验证空包流抛出参数空异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallAsync_NullPackage_ThrowsArgumentNullException(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(null!, null, cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("package");
    }

    /// <summary>
    /// 验证基础安装启用插件并发布安装事件
    /// </summary>
    [Test]
    public async Task InstallAsync_BasicPlugin_EnablesAndPublishesEvent()
    {
        using var testContext = new RegistryTestContext();
        var events = new List<FurionPluginInstalledEvent>();
        testContext.Bus.Subscribe<FurionPluginInstalledEvent>((e, _) => { events.Add(e); return Task.CompletedTask; }, "test");

        var chain = await testContext.InstallAsync(TestHelpers.Manifest("demo"));

        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.PluginId).IsEqualTo("demo");
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(testContext.Host.Activated).IsEquivalentTo(["demo"], CollectionOrdering.Matching);
        await Assert.That(testContext.Registry.IsInstalled("demo")).IsTrue();
        await Assert.That(Directory.Exists(testContext.Storage.GetInstallPath("demo"))).IsTrue();
        await Assert.That((await Assert.That(events).HasSingleItem())!.PluginId).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证开发模式插件激活且不写记录文件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeveloperPaths_ActivateWithoutLedger(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        File.WriteAllText(Path.Combine(directory, "furion-plugin.json"), JsonSerializer.Serialize(TestHelpers.Manifest("dev-plugin")));
        using var testContext = new RegistryTestContext(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperPaths = [directory],
            },
        });
        var lifecycle = (IFurionPluginRegistryLifecycle)testContext.Registry;

        await lifecycle.ActivatePendingAsync(cancellationToken);

        await Assert.That(testContext.Host.Activated).Contains("dev-plugin");
        await Assert.That(testContext.Registry.IsInstalled("dev-plugin")).IsFalse();
        await Assert.That(testContext.Registry.Find("dev-plugin")).IsNull();
    }

    /// <summary>
    /// 验证开发模式目录缺失、清单缺失与非法清单警告跳过
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeveloperPaths_InvalidDirectories_Skipped(CancellationToken cancellationToken)
    {
        var missing = Path.Combine(TestHelpers.CreateTempDirectory(), "ghost");
        var noManifest = TestHelpers.CreateTempDirectory();
        var badManifest = TestHelpers.CreateTempDirectory();
        File.WriteAllText(Path.Combine(badManifest, "furion-plugin.json"), "not json");
        using var testContext = new RegistryTestContext(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperPaths = [missing, noManifest, badManifest],
            },
        });
        var lifecycle = (IFurionPluginRegistryLifecycle)testContext.Registry;

        await lifecycle.ActivatePendingAsync(cancellationToken);

        await Assert.That(testContext.Host.Activated).IsEmpty();
    }

    /// <summary>
    /// 验证开发模式与已装插件冲突跳过
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeveloperPaths_ConflictWithInstalled_Skipped(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        File.WriteAllText(Path.Combine(directory, "furion-plugin.json"), JsonSerializer.Serialize(TestHelpers.Manifest("demo")));
        using var testContext = new RegistryTestContext(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperPaths = [directory],
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn,
            },
        });
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        testContext.Host.Activated.Clear();
        testContext.Host.AssemblyResolver = static pluginId => pluginId == "demo" ? typeof(IFurionPlugin).Assembly : null;
        var lifecycle = (IFurionPluginRegistryLifecycle)testContext.Registry;

        await lifecycle.ActivatePendingAsync(cancellationToken);

        await Assert.That(testContext.Host.Activated).DoesNotContain("demo");
    }

    /// <summary>
    /// 验证开发模式插件装载失败只记录跳过且不阻断启动
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeveloperPaths_ActivationFailure_IsSkippedWithoutBlockingStartup(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        File.WriteAllText(Path.Combine(directory, "furion-plugin.json"), JsonSerializer.Serialize(TestHelpers.Manifest("dev-broken")));
        using var testContext = new RegistryTestContext(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperPaths = [directory],
            },
        });
        testContext.Host.ActivateError = new FileNotFoundException("The developer plugin entry assembly vanished.");
        var lifecycle = (IFurionPluginRegistryLifecycle)testContext.Registry;

        await lifecycle.ActivatePendingAsync(cancellationToken);

        await Assert.That(testContext.Host.Activated).DoesNotContain("dev-broken");
    }

    /// <summary>
    /// 验证生产环境且无调试器时绝不直载开发插件，即使显式配置 DeveloperPaths 也只忽略，不激活、不阻断启动
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeveloperPaths_ProductionEnvironment_Ignored(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        File.WriteAllText(Path.Combine(directory, "furion-plugin.json"), JsonSerializer.Serialize(TestHelpers.Manifest("dev-prod")));
        using var testContext = new RegistryTestContext(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperPaths = [directory],
            },
        }, environmentName: "Production");
        var lifecycle = (IFurionPluginRegistryLifecycle)testContext.Registry;

        await lifecycle.ActivatePendingAsync(cancellationToken);

        await Assert.That(testContext.Host.Activated).DoesNotContain("dev-prod");
        await Assert.That(testContext.Registry.IsActive("dev-prod")).IsFalse();
        await Assert.That(testContext.Registry.IsInstalled("dev-prod")).IsFalse();
    }

    /// <summary>
    /// 验证环境变量与选项并集激活
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeveloperPaths_EnvironmentVariableMerged(CancellationToken cancellationToken)
    {
        var fromOptions = TestHelpers.CreateTempDirectory();
        File.WriteAllText(Path.Combine(fromOptions, "furion-plugin.json"), JsonSerializer.Serialize(TestHelpers.Manifest("dev-a")));
        var fromEnvironment = TestHelpers.CreateTempDirectory();
        File.WriteAllText(Path.Combine(fromEnvironment, "furion-plugin.json"), JsonSerializer.Serialize(TestHelpers.Manifest("dev-b")));
        Environment.SetEnvironmentVariable("FURION_DEVELOPER_PLUGINS", fromEnvironment);
        try
        {
            using var testContext = new RegistryTestContext(options: new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [fromOptions],
                },
            });
            var lifecycle = (IFurionPluginRegistryLifecycle)testContext.Registry;

            await lifecycle.ActivatePendingAsync(cancellationToken);

            await Assert.That(testContext.Host.Activated).Contains("dev-a");
            await Assert.That(testContext.Host.Activated).Contains("dev-b");
        }
        finally
        {
            Environment.SetEnvironmentVariable("FURION_DEVELOPER_PLUGINS", null);
        }
    }

    /// <summary>
    /// 验证开发来源直载插件在运行时不可卸载/启停，返回专门错误码而非笼统的未安装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeveloperPaths_RuntimeLifecycleChange_ThrowsNotManageable(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        File.WriteAllText(Path.Combine(directory, "furion-plugin.json"), JsonSerializer.Serialize(TestHelpers.Manifest("dev-managed")));
        using var testContext = new RegistryTestContext(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperPaths = [directory],
            },
        });
        var lifecycle = (IFurionPluginRegistryLifecycle)testContext.Registry;
        await lifecycle.ActivatePendingAsync(cancellationToken);
        await Assert.That(testContext.Host.Activated).Contains("dev-managed");

        var uninstall = (await Assert.That(async () => await testContext.Registry.UninstallAsync("dev-managed", null, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(uninstall.Code).IsEqualTo("plugin.developer_source_not_manageable");
        var disable = (await Assert.That(async () => await testContext.Registry.DisableAsync("dev-managed", null, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(disable.Code).IsEqualTo("plugin.developer_source_not_manageable");
        var enable = (await Assert.That(async () => await testContext.Registry.EnableAsync("dev-managed", cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(enable.Code).IsEqualTo("plugin.developer_source_not_manageable");
    }

    /// <summary>
    /// 验证同标识的开发来源插件不能被包安装或升级覆盖
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeveloperPaths_InstallOrUpgradeSameId_ThrowsNotManageable(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        File.WriteAllText(Path.Combine(directory, "furion-plugin.json"), JsonSerializer.Serialize(TestHelpers.Manifest("dev-replace")));
        using var testContext = new RegistryTestContext(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperPaths = [directory],
            },
        });
        var lifecycle = (IFurionPluginRegistryLifecycle)testContext.Registry;
        await lifecycle.ActivatePendingAsync(cancellationToken);

        using var installPackage = TestHelpers.PackageWithManifest(TestHelpers.Manifest("dev-replace"));
        var install = (await Assert.That(async () => await testContext.Registry.InstallAsync(installPackage, new FurionInstallOptions { ReplaceExisting = true }, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(install.Code).IsEqualTo("plugin.developer_source_not_manageable");

        using var upgradePackage = TestHelpers.PackageWithManifest(TestHelpers.Manifest("dev-replace", version: "2.0.0"));
        var upgrade = (await Assert.That(async () => await testContext.Registry.UpgradeAsync(upgradePackage, null, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(upgrade.Code).IsEqualTo("plugin.developer_source_not_manageable");
        await Assert.That(testContext.Host.Activated).Contains("dev-replace");
    }

    /// <summary>
    /// 验证托管插件可以把运行中的开发来源插件当作已满足的依赖
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeveloperPaths_ManagedPluginDependingOnDeveloperPlugin_Installs(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        File.WriteAllText(Path.Combine(directory, "furion-plugin.json"), JsonSerializer.Serialize(TestHelpers.Manifest("dev-dependency")));
        using var testContext = new RegistryTestContext(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperPaths = [directory],
            },
        });
        var lifecycle = (IFurionPluginRegistryLifecycle)testContext.Registry;
        await lifecycle.ActivatePendingAsync(cancellationToken);

        using var package = TestHelpers.PackageWithManifest(TestHelpers.Manifest("managed-consumer", ["dev-dependency>=1.0.0"]));
        var chain = await testContext.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = false, AllowUnsigned = true }, cancellationToken);

        await Assert.That(chain).Contains(record => record.PluginId == "managed-consumer");
        await Assert.That(testContext.Registry.Find("managed-consumer")).IsNotNull();
    }

    /// <summary>
    /// 验证既未安装也无开发来源的标识仍报未安装，错误码不被开发来源码覆盖
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LifecycleChange_UnknownPlugin_ThrowsNotFound(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();

        var uninstall = (await Assert.That(async () => await testContext.Registry.UninstallAsync("ghost", null, cancellationToken)).ThrowsExactly<FurionPluginNotFoundException>())!;
        await Assert.That(uninstall.Code).IsEqualTo("plugin.not_found");
        var disable = (await Assert.That(async () => await testContext.Registry.DisableAsync("ghost", null, cancellationToken)).ThrowsExactly<FurionPluginNotFoundException>())!;
        await Assert.That(disable.Code).IsEqualTo("plugin.not_found");
        var enable = (await Assert.That(async () => await testContext.Registry.EnableAsync("ghost", cancellationToken)).ThrowsExactly<FurionPluginNotFoundException>())!;
        await Assert.That(enable.Code).IsEqualTo("plugin.not_found");
    }

    /// <summary>
    /// 验证开发模式插件随停机代停
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeveloperPaths_Shutdown_Deactivates(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        File.WriteAllText(Path.Combine(directory, "furion-plugin.json"), JsonSerializer.Serialize(TestHelpers.Manifest("dev-plugin")));
        using var testContext = new RegistryTestContext(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperPaths = [directory],
            },
        });
        var lifecycle = (IFurionPluginRegistryLifecycle)testContext.Registry;
        await lifecycle.ActivatePendingAsync(cancellationToken);
        testContext.Host.AssemblyResolver = static pluginId => pluginId == "dev-plugin" ? typeof(IFurionPlugin).Assembly : null;

        await lifecycle.ShutdownAsync(cancellationToken);

        await Assert.That(testContext.Host.Deactivated).Contains("dev-plugin");
    }

    /// <summary>
    /// 验证许可补给经管理面委派到注册中心，未安装目标仍报未安装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Administration_ProvisionLicense_DelegatesToRegistry(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var publicKey = rsa.ExportSubjectPublicKeyInfoPem();
        using var testContext = new RegistryTestContext(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                LicensePublicKey = publicKey,
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn,
            },
        });
        var manifest = new FurionPluginManifest { Id = "paid", Name = "paid", Version = "1.0.0", Entry = "paid.dll", License = "UNLICENSED", Licensing = new FurionPluginLicensing { Required = true } };
        await testContext.Registry.InstallAsync(TestHelpers.PackageWithManifest(manifest), new FurionInstallOptions { ActivateAfterInstall = false }, cancellationToken);

        IFurionPluginAdministration administration = new FurionPluginAdministration(testContext.Registry);
        await administration.ProvisionLicenseAsync("paid", BuildLicenseEnvelope("paid", "1.0.0", rsa), cancellationToken);

        var enabled = await testContext.Registry.EnableAsync("paid", cancellationToken);
        await Assert.That(enabled[0].State).IsEqualTo(FurionPluginState.Enabled);

        var ghost = (await Assert.That(() => administration.ProvisionLicenseAsync("ghost", "doc", cancellationToken)).ThrowsExactly<FurionPluginNotFoundException>())!;
        await Assert.That(ghost.Code).IsEqualTo("plugin.not_found");
    }

    /// <summary>
    /// 验证付费插件无许可激活失败并可补给许可后启用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PaidPlugin_LicenseRequired_ProvisionUnlocks(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var publicKey = rsa.ExportSubjectPublicKeyInfoPem();
        using var testContext = new RegistryTestContext(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                LicensePublicKey = publicKey,
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn,
            },
        });
        var manifest = new FurionPluginManifest { Id = "paid", Name = "paid", Version = "1.0.0", Entry = "paid.dll", License = "UNLICENSED", Licensing = new FurionPluginLicensing { Required = true } };

        var chain = await testContext.InstallAsync(manifest);
        await Assert.That((await Assert.That(chain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Failed);
        await Assert.That(testContext.Host.Activated).IsEmpty();

        await testContext.Registry.ProvisionLicenseAsync("paid", BuildLicenseEnvelope("paid", "1.0.0", rsa), cancellationToken);
        var enabled = await testContext.Registry.EnableAsync("paid", cancellationToken);

        await Assert.That(enabled[0].State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(testContext.Host.Activated).IsEquivalentTo(["paid"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证纯前端插件同样受许可门约束
    /// </summary>
    [Test]
    public async Task PaidFrontendPlugin_LicenseRequired_ActivationFails()
    {
        using var rsa = RSA.Create(2048);
        var publicKey = rsa.ExportSubjectPublicKeyInfoPem();
        using var testContext = new RegistryTestContext(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                LicensePublicKey = publicKey,
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn,
            },
        });
        var manifest = new FurionPluginManifest
        {
            Id = "paid-frontend",
            Name = "paid-frontend",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" },
            License = "UNLICENSED",
            Licensing = new FurionPluginLicensing { Required = true }
        };

        var chain = await testContext.InstallAsync(manifest);

        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Failed);
        await Assert.That(testContext.Host.Activated).IsEmpty();
    }

    /// <summary>
    /// 验证宿主失配的许可激活失败
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PaidPlugin_HostMismatchLicense_ActivationFails(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var publicKey = rsa.ExportSubjectPublicKeyInfoPem();
        using var testContext = new RegistryTestContext(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                LicensePublicKey = publicKey,
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn,
            },
        });
        var manifest = new FurionPluginManifest { Id = "paid", Name = "paid", Version = "1.0.0", Entry = "paid.dll", License = "UNLICENSED", Licensing = new FurionPluginLicensing { Required = true } };
        await testContext.Registry.InstallAsync(TestHelpers.PackageWithManifest(manifest), new FurionInstallOptions { ActivateAfterInstall = false }, cancellationToken);
        await testContext.Registry.ProvisionLicenseAsync("paid", BuildLicenseEnvelope("paid", "1.0.0", rsa, fingerprint: "another-host"), cancellationToken);

        var enabled = await testContext.Registry.EnableAsync("paid", cancellationToken);

        await Assert.That(enabled[0].State).IsEqualTo(FurionPluginState.Failed);
        await Assert.That(testContext.Host.Activated).IsEmpty();
    }

    /// <summary>
    /// 验证许可补给参数校验与未安装拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ProvisionLicense_InvalidArguments_Throw(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));

        var exception = (await Assert.That(() => testContext.Registry.ProvisionLicenseAsync(" ", "doc", cancellationToken)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
        var exception2 = (await Assert.That(() => testContext.Registry.ProvisionLicenseAsync("demo", null!, cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("licenseDocument");
        var exception3 = (await Assert.That(() => testContext.Registry.ProvisionLicenseAsync("ghost", "doc", cancellationToken)).ThrowsExactly<FurionPluginNotFoundException>())!;
        await Assert.That(exception3.Code).IsEqualTo("plugin.not_found");
        await Assert.That(exception3.PluginId).IsEqualTo("ghost");
    }

    /// <summary>
    /// 验证许可随卸载清理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_RemovesProvisionedLicense(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext(options: new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                LicensePublicKey = "unused",
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn,
            },
        });
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        await testContext.Registry.ProvisionLicenseAsync("demo", "doc", cancellationToken);
        var licensePath = Path.Combine(testContext.TempDirectory, "furion-data", "licenses", "demo.furion");
        await Assert.That(File.Exists(licensePath)).IsTrue();

        await testContext.Registry.UninstallAsync("demo", cancellationToken: cancellationToken);

        await Assert.That(File.Exists(licensePath)).IsFalse();
    }

    /// <summary>
    /// 构建许可信封
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本</param>
    /// <param name="rsa">签名私钥</param>
    /// <param name="fingerprint">宿主指纹</param>
    /// <returns>许可信封 JSON</returns>
    private static string BuildLicenseEnvelope(string pluginId, string version, RSA rsa, string? fingerprint = null)
    {
        var resolvedFingerprint = fingerprint ?? TestHelpers.HostFingerprint();
        var payload = pluginId + "\n" + version + "\n" + resolvedFingerprint + "\n2000-01-01T00:00:00Z\n";
        var envelope = new FurionLicenseVerifier.FurionLicenseEnvelope(pluginId, version, resolvedFingerprint, "2000-01-01T00:00:00Z", null, Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(payload), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)));
        return JsonSerializer.Serialize(envelope);
    }

    /// <summary>
    /// 验证无入口程序集的前端型插件安装即激活
    /// </summary>
    [Test]
    public async Task InstallAsync_FrontendOnly_ActivatesImmediately()
    {
        using var testContext = new RegistryTestContext();
        var manifest = new FurionPluginManifest
        {
            Id = "theme",
            Name = "theme",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };

        var chain = await testContext.InstallAsync(manifest);

        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(testContext.Host.Activated).IsEmpty();
        await Assert.That(testContext.Registry.IsActive("theme")).IsTrue();
        await Assert.That(testContext.Registry.PendingRestarts).IsEmpty();
    }

    /// <summary>
    /// 验证前端型插件禁用即失效、启用即恢复且无需待重启
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisableAndEnable_FrontendOnly_TogglesActivity(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = new FurionPluginManifest
        {
            Id = "theme",
            Name = "theme",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        await testContext.InstallAsync(manifest);

        await testContext.Registry.DisableAsync("theme", cancellationToken: cancellationToken);
        await Assert.That(testContext.Registry.IsActive("theme")).IsFalse();
        await Assert.That(testContext.Registry.PendingRestarts).IsEmpty();

        await testContext.Registry.EnableAsync("theme", cancellationToken);
        await Assert.That(testContext.Registry.IsActive("theme")).IsTrue();
        await Assert.That(testContext.Registry.PendingRestarts).IsEmpty();
    }

    /// <summary>
    /// 验证已回收上下文的禁用待重启条目可撤销并重新启用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EnableAsync_DisablePendingRestartWithReclaimedContext_RevokesAndEnables(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = new FurionPluginManifest
        {
            Id = "theme",
            Name = "theme",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        await testContext.InstallAsync(manifest);
        await testContext.Registry.DisableAsync("theme", cancellationToken: cancellationToken);
        await testContext.Registry.DrainReclamationsAsync("theme", cancellationToken);
        testContext.Ledger.RegisterRestart("theme", "1.0.0", FurionDefaults.PendingRestartReasonDisable);

        await Assert.That(testContext.Registry.PendingRestarts).Contains(static entry => entry.PluginId == "theme" && entry.Reason == FurionDefaults.PendingRestartReasonDisable);

        var chain = await testContext.Registry.EnableAsync("theme", cancellationToken);

        await Assert.That(testContext.Registry.IsActive("theme")).IsTrue();
        await Assert.That(testContext.Registry.PendingRestarts).IsEmpty();
        await Assert.That(chain).Contains(static entry => entry.PluginId == "theme");
    }

    /// <summary>
    /// 验证前端型插件卸载不产生待重启记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_FrontendOnly_NoPendingRestart(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = new FurionPluginManifest
        {
            Id = "theme",
            Name = "theme",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        await testContext.InstallAsync(manifest);

        await testContext.Registry.UninstallAsync("theme", cancellationToken: cancellationToken);

        await Assert.That(testContext.Registry.IsInstalled("theme")).IsFalse();
        await Assert.That(testContext.Registry.PendingRestarts).IsEmpty();
    }

    /// <summary>
    /// 验证不激活安装停留在已安装状态
    /// </summary>
    [Test]
    public async Task InstallAsync_WithoutActivation_StaysInstalled()
    {
        using var testContext = new RegistryTestContext();

        var chain = await testContext.InstallAsync(TestHelpers.Manifest("demo"), new FurionInstallOptions { ActivateAfterInstall = false });

        await Assert.That((await Assert.That(chain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Installed);
        await Assert.That(testContext.Host.Activated).IsEmpty();
        await Assert.That(testContext.Registry.IsInstalled("demo")).IsTrue();
    }

    /// <summary>
    /// 验证公开路径前缀只由大脑按挂载槽位拼接
    /// </summary>
    [Test]
    public async Task GetPublicPrefix_ByMountSlot_ReturnsBrainComposedPrefix()
    {
        using var testContext = new RegistryTestContext();
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Entry = "demo.dll",
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html", BasePath = "app" }
        };

        await testContext.InstallAsync(manifest);

        await Assert.That(testContext.Registry.GetPublicPrefix("demo")).IsEqualTo("/furion/demo");
        await Assert.That(testContext.Registry.GetFrontendPrefix("demo")).IsEqualTo("/furion/demo/app");
        await Assert.That(FurionPluginMountSlot.Admin.GetPrefixBody("demo", "/furion")).IsEqualTo("furion");
        await Assert.That(FurionPluginMountSlot.Root.GetPrefixBody("demo", "/furion")).IsEqualTo(string.Empty);
        await Assert.That(() => testContext.Registry.GetPublicPrefix("ghost")).ThrowsExactly<FurionPluginNotFoundException>();
    }

    /// <summary>
    /// 验证安装选项缺省时安装即启用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallAsync_DefaultOptions_Activates(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();

        var chain = await testContext.Registry.InstallAsync(TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo")), cancellationToken: cancellationToken);

        await Assert.That((await Assert.That(chain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(testContext.Host.Activated).IsNotEmpty();
        await Assert.That(testContext.Registry.IsInstalled("demo")).IsTrue();
    }

    /// <summary>
    /// 验证激活失败标记失败状态并发布失败事件
    /// </summary>
    [Test]
    public async Task InstallAsync_ActivationFailure_MarksFailedAndPublishesEvent()
    {
        using var testContext = new RegistryTestContext();
        testContext.Host.ActivateError = new InvalidOperationException("boom");
        var failedEvents = new List<FurionPluginFailedEvent>();
        testContext.Bus.Subscribe<FurionPluginFailedEvent>((e, _) => { failedEvents.Add(e); return Task.CompletedTask; }, "test");

        var chain = await testContext.InstallAsync(TestHelpers.Manifest("demo"));

        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Failed);
        await Assert.That(record.Failure).Contains("boom");
        await Assert.That((await Assert.That(failedEvents).HasSingleItem())!.PluginId).IsEqualTo("demo");
        await Assert.That(testContext.Registry.Find("demo")!.State).IsEqualTo(record.State);
    }

    /// <summary>
    /// 验证启动重试失败插件一次，仍失败时给出原因与恢复动作
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActivatePendingAsync_FailedRecord_RetriesOnceAndLogsFailure(CancellationToken cancellationToken)
    {
        var logger = new RegistryRecordingLogger();
        using var testContext = new RegistryTestContext(logger: logger);
        testContext.Host.ActivateError = new InvalidOperationException("boom");
        _ = await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        await Assert.That(testContext.Registry.Find("demo")!.State).IsEqualTo(FurionPluginState.Failed);
        logger.Entries.Clear();

        await ((IFurionPluginRegistryLifecycle)testContext.Registry).ActivatePendingAsync(cancellationToken);

        await Assert.That(logger.Entries).Contains(entry => entry.Level is LogLevel.Information && entry.Message.Contains("Retrying failed plugin"));
        var warning = (await Assert.That(logger.Entries).HasSingleItem(entry => entry.Level is LogLevel.Warning && entry.Message.Contains("demo")))!;
        await Assert.That(warning.Message).Contains("was retried once at startup and failed again");
        await Assert.That(warning.Message).Contains("boom");
        await Assert.That(warning.Message).Contains("Re-enable it or reinstall the package to retry");
        await Assert.That(testContext.Host.Activated).DoesNotContain("demo");
    }

    /// <summary>
    /// 验证修复失败原因后启动重试把插件恢复为启用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActivatePendingAsync_FixedFailure_RecoversFailedPlugin(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        testContext.Host.ActivateError = new InvalidOperationException("boom");
        _ = await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        await Assert.That(testContext.Registry.Find("demo")!.State).IsEqualTo(FurionPluginState.Failed);

        testContext.Host.ActivateError = null;
        await ((IFurionPluginRegistryLifecycle)testContext.Registry).ActivatePendingAsync(cancellationToken);

        await Assert.That(testContext.Registry.Find("demo")!.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(testContext.Host.Activated).Contains("demo");
    }

    /// <summary>
    /// 收集注册中心全部日志的假日志记录器
    /// </summary>
    /// <remarks>
    /// IsEnabled 永远返回真，每条日志连同级别一起存进 Entries 列表。
    /// 测试用它断言注册中心输出了哪些警告与错误，比如失败插件重启时不再重试。
    /// </remarks>
    private sealed class RegistryRecordingLogger : ILogger<FurionPluginRegistry>
    {
        /// <summary>
        /// 已记录的级别与消息
        /// </summary>
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }

    /// <summary>
    /// 验证激活取消异常向上传播
    /// </summary>
    [Test]
    public async Task InstallAsync_ActivationCanceled_PropagatesOperationCanceled()
    {
        using var testContext = new RegistryTestContext();
        testContext.Host.ActivateError = new OperationCanceledException();

        await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest("demo"))).Throws<OperationCanceledException>();
    }

    /// <summary>
    /// 验证超大包被拒绝
    /// </summary>
    [Test]
    public async Task InstallAsync_OversizedPackage_ThrowsInvalidPackage()
    {
        using var testContext = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                MaxPackageSizeBytes = 8,
            },
        });

        var exception = (await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest("demo"))).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证复制期间下调包大小上限时复检拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallAsync_LimitLoweredDuringCopy_ThrowsInvalidPackage(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                MaxPackageSizeBytes = 1024 * 1024,
            },
        });
        using var package = new GatedPackageStream(TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo")));
        var install = testContext.Registry.InstallAsync(package, null, cancellationToken);
        await package.Started.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        testContext.Options.PluginHost.MaxPackageSizeBytes = 16;
        package.Release();

        var exception = (await Assert.That(async () => await install).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        await Assert.That(exception.Message).Contains("exceeds the limit 16 bytes");
        await Assert.That(testContext.Registry.IsInstalled("demo")).IsFalse();
    }

    /// <summary>
    /// 验证非法 zip 被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallAsync_InvalidZip_ThrowsInvalidPackage(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        using var package = new MemoryStream("not a zip"u8.ToArray());

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(package, null, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证缺少清单的包被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallAsync_MissingManifest_ThrowsManifestNotFound(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        using var package = TestHelpers.Package(("readme.txt", "x"));

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(package, null, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.manifest_not_found");
    }

    /// <summary>
    /// 验证非法清单被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallAsync_InvalidManifest_ThrowsInvalidManifest(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        using var package = TestHelpers.Package(("furion-plugin.json", """{ "id": "Bad", "name": "n", "version": "1.0.0", "entry": "Bad.dll" }"""));

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(package, null, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");
    }

    /// <summary>
    /// 验证占用大脑保留标识被拒绝
    /// </summary>
    [Test]
    public async Task InstallAsync_BrainReservedId_ThrowsIdReserved()
    {
        using var testContext = new RegistryTestContext();

        var exception = (await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest(FurionDefaults.BrainId))).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.id_reserved");
    }

    /// <summary>
    /// 验证非随宿主通道占用官方命名空间前缀被拒绝
    /// </summary>
    [Test]
    public async Task InstallAsync_OfficialNamespacePrefix_ThrowsIdReserved()
    {
        using var testContext = new RegistryTestContext();

        var exception = (await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest("furion-demo"))).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.id_reserved");
        await Assert.That(exception.Message).Contains("furion-demo");
    }

    /// <summary>
    /// 验证已安装且不允许替换时被拒绝
    /// </summary>
    [Test]
    public async Task InstallAsync_ExistingWithoutReplace_ThrowsAlreadyInstalled()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "1.0.0"));

        var exception = (await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "2.0.0"), new FurionInstallOptions { ReplaceExisting = false })).ThrowsExactly<FurionPluginAlreadyInstalledException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.already_installed");

        await Assert.That(exception.PluginId).IsEqualTo("demo");
        await Assert.That(exception.InstalledVersion).IsEqualTo("1.0.0");
    }

    /// <summary>
    /// 验证已安装且允许替换时升级成功
    /// </summary>
    [Test]
    public async Task InstallAsync_ExistingWithReplace_Succeeds()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "1.0.0"));

        var records = await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "2.0.0"), new FurionInstallOptions { ReplaceExisting = true });

        var record = (await Assert.That(records).HasSingleItem())!;
        await Assert.That(record.PluginId).IsEqualTo("demo");
        await Assert.That(record.Manifest.Version.ToString()).IsEqualTo("2.0.0");
    }

    /// <summary>
    /// 验证降级默认被拒绝且显式允许后成功
    /// </summary>
    [Test]
    public async Task InstallAsync_Downgrade_DeniedByDefault_AllowedExplicitly()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "2.0.0"));

        var denied = (await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "1.0.0"), new FurionInstallOptions { ReplaceExisting = true })).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(denied.Code).IsEqualTo("plugin.downgrade_denied");

        var records = await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "1.0.0"), new FurionInstallOptions { ReplaceExisting = true, AllowDowngrade = true });
        await Assert.That((await Assert.That(records).HasSingleItem())!.Manifest.Version.ToString()).IsEqualTo("1.0.0");
    }

    /// <summary>
    /// 验证缺失依赖且无目录时被拒绝
    /// </summary>
    [Test]
    public async Task InstallAsync_MissingDependencyWithoutCatalog_ThrowsMissing()
    {
        using var testContext = new RegistryTestContext();

        var exception = (await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest("a", ["ghost"]), new FurionInstallOptions { AutoInstallDependencies = false })).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.missing");
    }

    /// <summary>
    /// 验证经目录递归自动安装传递依赖且按拓扑排序
    /// </summary>
    [Test]
    public async Task InstallAsync_WithCatalog_InstallsTransitiveDependenciesInOrder()
    {
        using var testContext = new RegistryTestContext(withCatalog: true);
        testContext.Catalog.Add("b", TestHelpers.Manifest("b", dependencies: ["c"]));
        testContext.Catalog.Add("c", TestHelpers.Manifest("c"));

        var chain = await testContext.InstallAsync(TestHelpers.Manifest("a", ["b"]));

        await Assert.That(chain.Select(record => record.PluginId)).IsEquivalentTo(["c", "b", "a"], CollectionOrdering.Matching);
        await Assert.That(testContext.Registry.IsInstalled("c")).IsTrue();
        await Assert.That(testContext.Registry.IsInstalled("b")).IsTrue();
        await Assert.That(testContext.Host.Activated).IsEquivalentTo(["c", "b", "a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证目录无对应包时抛出缺失依赖
    /// </summary>
    [Test]
    public async Task InstallAsync_CatalogReturnsNull_ThrowsMissing()
    {
        using var testContext = new RegistryTestContext(withCatalog: true);

        var exception = (await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest("a", ["ghost"]))).ThrowsExactly<FurionPluginDependencyException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.missing");
    }

    /// <summary>
    /// 验证目录包版本低于要求时被拒绝
    /// </summary>
    [Test]
    public async Task InstallAsync_CatalogVersionTooLow_ThrowsVersionMismatch()
    {
        using var testContext = new RegistryTestContext(withCatalog: true);
        testContext.Catalog.Add("b", TestHelpers.Manifest("b", version: "1.0.0"));

        var exception = (await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest("a", ["b>=2.0.0"]))).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.version_mismatch");
    }

    /// <summary>
    /// 验证同一依赖经传递路径先访问后，直接声明的版本约束仍然生效
    /// </summary>
    [Test]
    public async Task InstallAsync_TransitiveDependencyVisitedBeforeDirectConstraint_ThrowsVersionMismatch()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b", version: "1.0.0"));
        await testContext.InstallAsync(TestHelpers.Manifest("c", ["b"]));

        var exception = (await Assert.That(async () => await
            testContext.InstallAsync(TestHelpers.Manifest("a", ["c", "b>=2.0.0"]))).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.version_mismatch");
        await Assert.That(testContext.Registry.IsInstalled("a")).IsFalse();
    }

    /// <summary>
    /// 验证依赖大脑恒满足且不触发目录
    /// </summary>
    [Test]
    public async Task InstallAsync_BrainDependency_Succeeds()
    {
        using var testContext = new RegistryTestContext();

        var chain = await testContext.InstallAsync(TestHelpers.Manifest("a", [FurionDefaults.BrainId]));

        await Assert.That(chain.Select(record => record.PluginId)).IsEquivalentTo(["a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证依赖自身被拒绝
    /// </summary>
    [Test]
    public async Task InstallAsync_SelfDependency_ThrowsSelf()
    {
        using var testContext = new RegistryTestContext();

        var exception = (await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest("a", ["a"]))).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.self");
    }

    /// <summary>
    /// 验证目录包之间循环依赖给出完整路径
    /// </summary>
    [Test]
    public async Task InstallAsync_CatalogCycle_ThrowsCycleWithPath()
    {
        using var testContext = new RegistryTestContext(withCatalog: true);
        testContext.Catalog.Add("a", TestHelpers.Manifest("a", ["b"]));
        testContext.Catalog.Add("b", TestHelpers.Manifest("b", ["a"]));

        var exception = (await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest("a", ["b"]))).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.cycle");
        await Assert.That(exception.Chain).IsEquivalentTo(["a", "b", "a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证被禁用依赖安装时自动启用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallAsync_DisabledDependency_AutoEnables(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b"));
        await testContext.Registry.DisableAsync("b", null, cancellationToken);
        await Assert.That(testContext.Host.Activated).IsEquivalentTo(["b"], CollectionOrdering.Matching);

        var chain = await testContext.InstallAsync(TestHelpers.Manifest("a", ["b"]));

        await Assert.That(chain.Select(record => record.PluginId)).IsEquivalentTo(["b", "a"], CollectionOrdering.Matching);
        await Assert.That(chain[0].State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(testContext.Host.Activated).IsEquivalentTo(["b", "b", "a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证关闭自动启用后依赖被禁用时被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallAsync_DisabledDependencyWithAutoEnableOff_ThrowsDisabled(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b"));
        await testContext.Registry.DisableAsync("b", null, cancellationToken);

        var exception = (await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest("a", ["b"]), new FurionInstallOptions { AutoEnableDependencies = false })).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.disabled");
        await Assert.That(exception.Chain).IsEquivalentTo(["b"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证已安装未启用的依赖自动启用
    /// </summary>
    [Test]
    public async Task InstallAsync_DormantDependency_AutoEnables()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b"), new FurionInstallOptions { ActivateAfterInstall = false });

        var chain = await testContext.InstallAsync(TestHelpers.Manifest("a", ["b"]));

        await Assert.That(chain.Select(record => record.PluginId)).IsEquivalentTo(["b", "a"], CollectionOrdering.Matching);
        await Assert.That(testContext.Registry.Find("b")!.State).IsEqualTo(FurionPluginState.Enabled);
    }

    /// <summary>
    /// 验证升级满足反向依赖者约束时成功
    /// </summary>
    [Test]
    public async Task InstallAsync_UpgradeSatisfyingDependents_Succeeds()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b", version: "1.0.0"));
        await testContext.InstallAsync(TestHelpers.Manifest("c"));
        await testContext.InstallAsync(TestHelpers.Manifest("a", ["c", "b"]));

        var chain = await testContext.InstallAsync(TestHelpers.Manifest("b", version: "2.0.0"));

        await Assert.That((await Assert.That(chain).HasSingleItem())!.PluginId).IsEqualTo("b");
        await Assert.That(testContext.Registry.Find("b")!.Manifest.Version).IsEqualTo("2.0.0");
        await Assert.That(testContext.Registry.IsInstalled("a")).IsTrue();
        await Assert.That(testContext.Host.Deactivated).Contains("b");
    }

    /// <summary>
    /// 验证同版本重装替换记录
    /// </summary>
    [Test]
    public async Task InstallAsync_SameVersionReplace_Succeeds()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b", version: "1.0.0"));

        var chain = await testContext.InstallAsync(TestHelpers.Manifest("b", version: "1.0.0"));

        await Assert.That((await Assert.That(chain).HasSingleItem())!.PluginId).IsEqualTo("b");
        await Assert.That(testContext.Host.Deactivated).Contains("b");
        await Assert.That(testContext.Registry.IsInstalled("b")).IsTrue();
    }

    /// <summary>
    /// 验证升级破坏反向依赖者版本约束时被拒绝
    /// </summary>
    [Test]
    public async Task InstallAsync_UpgradeBreakingDependent_ThrowsVersionMismatch()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b", version: "2.0.0"));
        await testContext.InstallAsync(TestHelpers.Manifest("c"));
        await testContext.InstallAsync(TestHelpers.Manifest("a", ["b>=2.0.0", "c"]));

        var exception = (await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest("b", version: "1.0.0"))).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.version_mismatch");
        await Assert.That(testContext.Registry.Find("b")!.Manifest.Version).IsEqualTo("2.0.0");
        await Assert.That(testContext.Registry.IsInstalled("a")).IsTrue();
    }

    /// <summary>
    /// 验证卸载未安装插件抛出未找到异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UninstallAsync_NotInstalled_ThrowsNotFound(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();

        var exception = (await Assert.That(async () => await testContext.Registry.UninstallAsync("missing", null, cancellationToken)).ThrowsExactly<FurionPluginNotFoundException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.not_found");
    }

    /// <summary>
    /// 验证卸载大脑被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UninstallAsync_Brain_ThrowsBrainNotRemovable(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();

        var exception = (await Assert.That(async () => await testContext.Registry.UninstallAsync(FurionDefaults.BrainId, null, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.furion_not_removable");
    }

    /// <summary>
    /// 验证存在反向依赖者时卸载被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UninstallAsync_BlockedByDependent_ThrowsBlockedBy(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b"));
        await testContext.InstallAsync(TestHelpers.Manifest("a", ["b"]));

        var exception = (await Assert.That(async () => await testContext.Registry.UninstallAsync("b", null, cancellationToken)).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.blocked_by");
        await Assert.That(exception.Chain).IsEquivalentTo(["a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证级联卸载按依赖者在前顺序完成
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UninstallAsync_Cascade_UninstallsDependentsFirst(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b"));
        await testContext.InstallAsync(TestHelpers.Manifest("a", ["b"]));

        var chain = await testContext.Registry.UninstallAsync("b", new FurionUninstallOptions { Cascade = true }, cancellationToken);
        await testContext.Registry.DrainReclamationsAsync(null, cancellationToken);

        await Assert.That(chain.Select(record => record.PluginId)).IsEquivalentTo(["a", "b"], CollectionOrdering.Matching);
        await Assert.That(testContext.Registry.Installed).IsEmpty();
        await Assert.That(testContext.Host.Deactivated).IsEquivalentTo(["a", "b"], CollectionOrdering.Matching);
        await Assert.That(Directory.Exists(testContext.Storage.GetInstallPath("a"))).IsFalse();
        await Assert.That(Directory.Exists(testContext.Storage.GetInstallPath("b"))).IsFalse();
    }

    /// <summary>
    /// 验证卸载抹除订阅、能力、记录、文件并发布事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UninstallAsync_RemovesAllPluginFootprints(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        testContext.Bus.Subscribe<string>((_, _) => Task.CompletedTask, "demo");
        var events = new List<FurionPluginUninstalledEvent>();
        testContext.Bus.Subscribe<FurionPluginUninstalledEvent>((e, _) => { events.Add(e); return Task.CompletedTask; }, "test");

        await testContext.Registry.UninstallAsync("demo", new FurionUninstallOptions { RemoveData = true }, cancellationToken);
        await testContext.Registry.DrainReclamationsAsync("demo", cancellationToken);

        await Assert.That(testContext.Registry.IsInstalled("demo")).IsFalse();
        await Assert.That(Directory.Exists(testContext.Storage.GetInstallPath("demo"))).IsFalse();
        await Assert.That(testContext.Bus.SubscriptionCount(typeof(string))).IsEqualTo(0);
        await Assert.That((await Assert.That(events).HasSingleItem())!.PluginId).IsEqualTo("demo");
        await Assert.That((await Assert.That(events).HasSingleItem())!.RemoveData).IsTrue();
        await Assert.That((await Assert.That(events).HasSingleItem())!.AssemblyName).IsNull();
        await Assert.That((await Assert.That(events).HasSingleItem())!.AssemblyVersion).IsNull();
    }

    /// <summary>
    /// 验证保留数据卸载删除安装产物但保留数据目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UninstallAsync_KeepData_KeepsDataDirectoryAndRemovesInstall(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        var dataDirectory = DataDirectoryOf(testContext, "demo");
        Directory.CreateDirectory(dataDirectory);
        File.WriteAllText(Path.Combine(dataDirectory, "keep.txt"), "keep");

        await testContext.Registry.UninstallAsync("demo", new FurionUninstallOptions { RemoveData = false }, cancellationToken);
        await testContext.Registry.DrainReclamationsAsync("demo", cancellationToken);

        await Assert.That(testContext.Registry.IsInstalled("demo")).IsFalse();
        await Assert.That(Directory.Exists(testContext.Storage.GetInstallPath("demo"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(dataDirectory, "keep.txt"))).IsTrue();
    }

    /// <summary>
    /// 验证抹除数据卸载同时删除安装目录与数据目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UninstallAsync_RemoveData_DeletesInstallAndDataDirectories(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        var dataDirectory = DataDirectoryOf(testContext, "demo");
        Directory.CreateDirectory(dataDirectory);

        await testContext.Registry.UninstallAsync("demo", new FurionUninstallOptions { RemoveData = true }, cancellationToken);
        await testContext.Registry.DrainReclamationsAsync("demo", cancellationToken);

        await Assert.That(Directory.Exists(testContext.Storage.GetInstallPath("demo"))).IsFalse();
        await Assert.That(Directory.Exists(dataDirectory)).IsFalse();
    }

    /// <summary>
    /// 在待重启升级目录放入指定版本副本并登记台账条目
    /// </summary>
    /// <param name="testContext">测试上下文</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">待升级版本</param>
    /// <returns>暂存目录绝对路径</returns>
    private static string StagePendingUpgrade(RegistryTestContext testContext, string pluginId, string version)
    {
        var installPath = testContext.Storage.GetInstallPath(pluginId);
        var staged = Path.Combine(Path.GetDirectoryName(installPath)!, ".pending-upgrade", pluginId);
        Directory.CreateDirectory(staged);
        TestHelpers.WriteManifest(staged, TestHelpers.Manifest(pluginId, version: version));
        TestHelpers.WriteStagedUpgradeIntegrity(testContext.Options, testContext.TempDirectory, pluginId, staged);

        testContext.Ledger.RegisterRestart(pluginId, version, FurionDefaults.PendingRestartReasonUpgrade);
        return staged;
    }

    /// <summary>
    /// 在备份目录里写入与已安装版本一致的清单
    /// </summary>
    /// <param name="directory">备份目录</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本</param>
    private static void WriteBackupManifest(string directory, string pluginId, string version) =>
        File.WriteAllText(
            Path.Combine(directory, FurionDefaults.ManifestFileName),
            JsonSerializer.Serialize(TestHelpers.Manifest(pluginId, version: version)));

    /// <summary>
    /// 取得测试上下文里某个插件的数据目录
    /// </summary>
    /// <param name="testContext">测试上下文</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>数据目录绝对路径</returns>
    private static string DataDirectoryOf(RegistryTestContext testContext, string pluginId) =>
        Path.Combine(testContext.TempDirectory, testContext.Options.PluginHost.DataDirectory, pluginId);

    /// <summary>
    /// 验证空插件标识参数校验
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Operations_BlankPluginId_ThrowsArgumentException(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();

        var exception = (await Assert.That(async () => await testContext.Registry.UninstallAsync(" ", null, cancellationToken)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
        var exception2 = (await Assert.That(async () => await testContext.Registry.EnableAsync(" ", cancellationToken)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("pluginId");
        var exception3 = (await Assert.That(async () => await testContext.Registry.DisableAsync(" ", null, cancellationToken)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("pluginId");
        var exception4 = (await Assert.That(() => testContext.Registry.IsInstalled(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception4.ParamName).IsEqualTo("pluginId");
        var exception5 = (await Assert.That(() => testContext.Registry.Find(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception5.ParamName).IsEqualTo("pluginId");
        var exception6 = (await Assert.That(() => testContext.Registry.FindDependents(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception6.ParamName).IsEqualTo("pluginId");
    }

    /// <summary>
    /// 验证启用未安装插件抛出未找到异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EnableAsync_NotInstalled_ThrowsNotFound(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();

        var exception = (await Assert.That(async () => await testContext.Registry.EnableAsync("missing", cancellationToken)).ThrowsExactly<FurionPluginNotFoundException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.not_found");
    }

    /// <summary>
    /// 验证启用已启用插件为幂等空操作
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EnableAsync_AlreadyEnabled_ReturnsRecordOnly(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        var activatedBefore = testContext.Host.Activated.Count;

        var chain = await testContext.Registry.EnableAsync("demo", cancellationToken);

        await Assert.That((await Assert.That(chain).HasSingleItem())!.PluginId).IsEqualTo("demo");
        await Assert.That(testContext.Host.Activated).Count().IsEqualTo(activatedBefore);
    }

    /// <summary>
    /// 验证启用链依赖在前并激活
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EnableAsync_Chain_EnablesDependenciesFirst(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b"));
        await testContext.InstallAsync(TestHelpers.Manifest("a", ["b"]));
        await testContext.Registry.DisableAsync("b", new FurionDisableOptions { Cascade = true }, cancellationToken);
        await Assert.That(testContext.Host.Activated).IsEquivalentTo(["b", "a"], CollectionOrdering.Matching);

        var chain = await testContext.Registry.EnableAsync("a", cancellationToken);

        await Assert.That(chain.Select(record => record.PluginId)).IsEquivalentTo(["b", "a"], CollectionOrdering.Matching);
        await Assert.That(testContext.Registry.Find("b")!.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(testContext.Host.Activated).IsEquivalentTo(["b", "a", "b", "a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证失败状态插件重新启用重试激活
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EnableAsync_FailedState_RetriesActivation(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        testContext.Host.ActivateError = new InvalidOperationException("boom");
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        testContext.Host.ActivateError = null;

        var chain = await testContext.Registry.EnableAsync("demo", cancellationToken);

        await Assert.That((await Assert.That(chain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Enabled);
    }

    /// <summary>
    /// 验证启用激活失败标记失败状态
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EnableAsync_ActivationFailure_MarksFailed(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"), new FurionInstallOptions { ActivateAfterInstall = false });
        testContext.Host.ActivateError = new InvalidOperationException("boom");

        var chain = await testContext.Registry.EnableAsync("demo", cancellationToken);

        await Assert.That((await Assert.That(chain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Failed);
        await Assert.That(testContext.Registry.Find("demo")!.Failure).Contains("boom");
    }

    /// <summary>
    /// 验证启用激活取消异常向上传播
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EnableAsync_ActivationCanceled_PropagatesOperationCanceled(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"), new FurionInstallOptions { ActivateAfterInstall = false });
        testContext.Host.ActivateError = new OperationCanceledException();

        await Assert.That(async () => await testContext.Registry.EnableAsync("demo", cancellationToken)).Throws<OperationCanceledException>();
    }

    /// <summary>
    /// 验证启用依赖缺失时抛出缺失依赖
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EnableAsync_MissingDependency_ThrowsMissing(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.Store.SaveAsync(new FurionPluginRecord
        {
            PluginId = "a",
            Manifest = TestHelpers.Manifest("a", ["ghost"]),
            State = FurionPluginState.Disabled,
            InstallPath = "path",
            InstalledAt = DateTimeOffset.UtcNow
        }, cancellationToken);
        await testContext.Registry.InitializeAsync(cancellationToken);

        var exception = (await Assert.That(async () => await testContext.Registry.EnableAsync("a", cancellationToken)).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.missing");
    }

    /// <summary>
    /// 验证禁用未安装插件抛出未找到异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisableAsync_NotInstalled_ThrowsNotFound(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();

        var exception = (await Assert.That(async () => await testContext.Registry.DisableAsync("missing", null, cancellationToken)).ThrowsExactly<FurionPluginNotFoundException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.not_found");
    }

    /// <summary>
    /// 验证禁用已禁用插件为幂等空操作
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisableAsync_AlreadyDisabled_ReturnsRecordOnly(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"), new FurionInstallOptions { ActivateAfterInstall = false });
        await testContext.Registry.DisableAsync("demo", null, cancellationToken);

        var chain = await testContext.Registry.DisableAsync("demo", null, cancellationToken);

        await Assert.That((await Assert.That(chain).HasSingleItem())!.PluginId).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证存在反向依赖者时禁用被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisableAsync_BlockedByDependent_ThrowsBlockedBy(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b"));
        await testContext.InstallAsync(TestHelpers.Manifest("a", ["b"]));

        var exception = (await Assert.That(async () => await testContext.Registry.DisableAsync("b", null, cancellationToken)).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.blocked_by");
    }

    /// <summary>
    /// 验证级联禁用按依赖者在前顺序完成
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisableAsync_Cascade_DisablesDependentsFirst(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b"));
        await testContext.InstallAsync(TestHelpers.Manifest("a", ["b"]));

        var chain = await testContext.Registry.DisableAsync("b", new FurionDisableOptions { Cascade = true }, cancellationToken);

        await Assert.That(chain.Select(record => record.PluginId)).IsEquivalentTo(["a", "b"], CollectionOrdering.Matching);
        await Assert.That(chain).All(record => record.State == FurionPluginState.Disabled);
        await Assert.That(testContext.Host.Deactivated).IsEquivalentTo(["a", "b"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证基础禁用发布禁用事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisableAsync_Basic_DisablesAndPublishesEvent(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        var events = new List<FurionPluginDisabledEvent>();
        testContext.Bus.Subscribe<FurionPluginDisabledEvent>((e, _) => { events.Add(e); return Task.CompletedTask; }, "test");

        var chain = await testContext.Registry.DisableAsync("demo", null, cancellationToken);

        await Assert.That((await Assert.That(chain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Disabled);
        await Assert.That((await Assert.That(events).HasSingleItem())!.PluginId).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证禁用保留待重启升级副本与台账条目
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisableAsync_PendingUpgrade_KeepsStagedCopyAndEntry(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        var staged = StagePendingUpgrade(testContext, "demo", "2.0.0");

        await testContext.Registry.DisableAsync("demo", null, cancellationToken);

        await Assert.That(testContext.Registry.Find("demo")!.State).IsEqualTo(FurionPluginState.Disabled);
        await Assert.That(Directory.Exists(staged)).IsTrue();
        await Assert.That(testContext.Registry.PendingRestarts).Contains(entry => entry.PluginId == "demo" && entry.Reason == FurionDefaults.PendingRestartReasonUpgrade);
    }

    /// <summary>
    /// 验证清扫在有升级条目时保留该插件的待重启副本与备份，其他插件的备份照常清扫
    /// </summary>
    /// <remarks>
    /// 备份按归属插件逐个判断，一个插件待重启不影响其他插件的备份清扫。
    /// 条目撤销后再清扫，这个插件的副本与备份一并删除。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SweepPendingCleanup_PendingUpgrade_KeepsStagedCopyAndBackupUntilEntryRemoved(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.Store.SaveAsync(new FurionPluginRecord
        {
            PluginId = "other",
            Manifest = TestHelpers.Manifest("other", version: "1.0.0"),
            State = FurionPluginState.Enabled,
            InstallPath = Path.Combine("install", "other"),
            InstalledAt = DateTimeOffset.UnixEpoch,
            Entry = "other.dll"
        }, cancellationToken);
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        var staged = StagePendingUpgrade(testContext, "demo", "2.0.0");
        var backupRoot = Path.Combine(testContext.TempDirectory, testContext.Options.PluginHost.InstallDirectory, ".backup");
        var backup = Path.Combine(backupRoot, "demo." + Guid.NewGuid().ToString("N"));
        var otherBackup = Path.Combine(backupRoot, "other." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(backup);
        Directory.CreateDirectory(otherBackup);
        WriteBackupManifest(backup, "demo", "1.0.0");
        WriteBackupManifest(otherBackup, "other", "1.0.0");

        await ((IFurionPluginRegistryLifecycle)testContext.Registry).SweepPendingCleanupAsync(cancellationToken);

        await Assert.That(Directory.Exists(staged)).IsTrue();
        await Assert.That(Directory.Exists(backup)).IsTrue();
        await Assert.That(Directory.Exists(otherBackup)).IsFalse();

        testContext.Ledger.RemoveRestart("demo", FurionDefaults.PendingRestartReasonUpgrade);
        await ((IFurionPluginRegistryLifecycle)testContext.Registry).SweepPendingCleanupAsync(cancellationToken);

        await Assert.That(Directory.Exists(staged)).IsFalse();
        await Assert.That(Directory.Exists(backup)).IsFalse();
    }

    /// <summary>
    /// 验证重新启用先应用待重启升级再激活
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EnableAsync_PendingUpgrade_AppliesStagedCopyBeforeActivation(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        StagePendingUpgrade(testContext, "demo", "2.0.0");
        await testContext.Registry.DisableAsync("demo", null, cancellationToken);

        await testContext.Registry.EnableAsync("demo", cancellationToken);

        var record = testContext.Registry.Find("demo")!;
        await Assert.That(record.Manifest.Version).IsEqualTo("2.0.0");
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(testContext.Storage.PendingUpgradeExists("demo")).IsFalse();
        await Assert.That(testContext.Registry.PendingRestarts).DoesNotContain(entry => entry.PluginId == "demo");
    }

    /// <summary>
    /// 验证启动应用升级时跳过禁用插件并保留待重启条目
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ActivatePendingAsync_DisabledPluginWithPendingUpgrade_KeepsStagedCopy(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        var staged = StagePendingUpgrade(testContext, "demo", "2.0.0");
        await testContext.Registry.DisableAsync("demo", null, cancellationToken);

        await testContext.Registry.ActivatePendingAsync(cancellationToken);

        await Assert.That(testContext.Registry.Find("demo")!.State).IsEqualTo(FurionPluginState.Disabled);
        await Assert.That(Directory.Exists(staged)).IsTrue();
        await Assert.That(testContext.Registry.PendingRestarts).Contains(entry => entry.PluginId == "demo" && entry.Reason == FurionDefaults.PendingRestartReasonUpgrade);
    }

    /// <summary>
    /// 验证重载启用插件会先停后启并发布事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ReloadAsync_EnabledPlugin_StopsAndStarts(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        testContext.Host.Activated.Clear();
        testContext.Host.Deactivated.Clear();
        var reloading = new List<FurionPluginReloadingEvent>();
        var reloaded = new List<FurionPluginReloadedEvent>();
        testContext.Bus.Subscribe<FurionPluginReloadingEvent>((e, _) => { reloading.Add(e); return Task.CompletedTask; }, "test");
        testContext.Bus.Subscribe<FurionPluginReloadedEvent>((e, _) => { reloaded.Add(e); return Task.CompletedTask; }, "test");

        var chain = await testContext.Registry.ReloadAsync("demo", null, cancellationToken);

        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.PluginId).IsEqualTo("demo");
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(testContext.Host.Deactivated).IsEquivalentTo(["demo"], CollectionOrdering.Matching);
        await Assert.That(testContext.Host.Activated).IsEquivalentTo(["demo"], CollectionOrdering.Matching);
        await Assert.That((await Assert.That(reloading).HasSingleItem())!.PluginId).IsEqualTo("demo");
        await Assert.That((await Assert.That(reloaded).HasSingleItem())!.PluginId).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证未启用插件不能重载
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ReloadAsync_NotEnabled_ThrowsNotEnabled(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"), new FurionInstallOptions { ActivateAfterInstall = false });

        var exception = (await Assert.That(async () => await testContext.Registry.ReloadAsync("demo", null, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.reload_not_enabled");
    }

    /// <summary>
    /// 验证存在反向依赖者时拒绝重载
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ReloadAsync_WithDependent_ThrowsBlockedBy(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b"));
        await testContext.InstallAsync(TestHelpers.Manifest("a", ["b"]));

        var exception = (await Assert.That(async () => await testContext.Registry.ReloadAsync("b", null, cancellationToken)).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.blocked_by");
    }

    /// <summary>
    /// 验证重载激活失败会标记失败并发布失败事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ReloadAsync_ActivationFailure_MarksFailedAndPublishesEvent(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        testContext.Host.ActivateError = new InvalidOperationException("boom");
        var failures = new List<FurionPluginReloadFailedEvent>();
        testContext.Bus.Subscribe<FurionPluginReloadFailedEvent>((e, _) => { failures.Add(e); return Task.CompletedTask; }, "test");

        var chain = await testContext.Registry.ReloadAsync("demo", null, cancellationToken);

        await Assert.That((await Assert.That(chain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Failed);
        await Assert.That((await Assert.That(failures).HasSingleItem())!.PluginId).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证已安装清单按安装时间排序
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Installed_OrdersByInstalledAt(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var later = new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);
        var earlier = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await testContext.Store.SaveAsync(new FurionPluginRecord { PluginId = "a", Manifest = TestHelpers.Manifest("a"), State = FurionPluginState.Enabled, InstallPath = "p", InstalledAt = later }, cancellationToken);
        await testContext.Store.SaveAsync(new FurionPluginRecord { PluginId = "b", Manifest = TestHelpers.Manifest("b"), State = FurionPluginState.Enabled, InstallPath = "p", InstalledAt = earlier }, cancellationToken);
        await testContext.Registry.InitializeAsync(cancellationToken);

        await Assert.That(testContext.Registry.Installed.Select(record => record.PluginId)).IsEquivalentTo(["b", "a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证安装时间相同按标识排序
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Installed_SameInstalledAt_OrdersById(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var time = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await testContext.Store.SaveAsync(new FurionPluginRecord { PluginId = "b", Manifest = TestHelpers.Manifest("b"), State = FurionPluginState.Enabled, InstallPath = "p", InstalledAt = time }, cancellationToken);
        await testContext.Store.SaveAsync(new FurionPluginRecord { PluginId = "a", Manifest = TestHelpers.Manifest("a"), State = FurionPluginState.Enabled, InstallPath = "p", InstalledAt = time }, cancellationToken);
        await testContext.Registry.InitializeAsync(cancellationToken);

        await Assert.That(testContext.Registry.Installed.Select(record => record.PluginId)).IsEquivalentTo(["a", "b"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证反向依赖者查询
    /// </summary>
    [Test]
    public async Task FindDependents_ReturnsSortedDependents()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b"));
        await testContext.InstallAsync(TestHelpers.Manifest("a", ["b"]));
        await testContext.InstallAsync(TestHelpers.Manifest("c", ["b"]));

        await Assert.That(testContext.Registry.FindDependents("b")).IsEquivalentTo(["a", "c"], CollectionOrdering.Matching);
        await Assert.That(testContext.Registry.FindDependents("a")).IsEmpty();
    }

    /// <summary>
    /// 验证大脑与未安装插件的存在性查询
    /// </summary>
    [Test]
    public async Task IsInstalled_BrainAndMissing_ReflectState()
    {
        using var testContext = new RegistryTestContext();

        await Assert.That(testContext.Registry.IsInstalled(FurionDefaults.BrainId)).IsTrue();
        await Assert.That(testContext.Registry.IsInstalled("missing")).IsFalse();
        await Assert.That(testContext.Registry.Find(FurionDefaults.BrainId)).IsNull();
    }

    /// <summary>
    /// 验证初始化幂等
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_Twice_LoadsRecordsOnce(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.Store.SaveAsync(new FurionPluginRecord { PluginId = "a", Manifest = TestHelpers.Manifest("a"), State = FurionPluginState.Enabled, InstallPath = "p", InstalledAt = DateTimeOffset.UtcNow }, cancellationToken);

        await testContext.Registry.InitializeAsync(cancellationToken);
        await testContext.Registry.InitializeAsync(cancellationToken);

        await Assert.That(testContext.Registry.Installed).HasSingleItem();
    }

    /// <summary>
    /// 验证钻石依赖启用时已启用依赖被跳过
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EnableAsync_DiamondDependency_SkipsAlreadyEnabled(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("c"));
        await testContext.InstallAsync(TestHelpers.Manifest("b", ["c"]));
        await testContext.InstallAsync(TestHelpers.Manifest("a", ["b", "c"]));
        await testContext.Registry.DisableAsync("c", new FurionDisableOptions { Cascade = true }, cancellationToken);

        var chain = await testContext.Registry.EnableAsync("a", cancellationToken);

        await Assert.That(chain.Select(record => record.PluginId)).IsEquivalentTo(["c", "b", "a"], CollectionOrdering.Matching);
        await Assert.That(chain).All(record => record.State == FurionPluginState.Enabled);
    }

    /// <summary>
    /// 验证级联禁用时已禁用依赖被跳过
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisableAsync_Cascade_SkipsAlreadyDisabled(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b"));
        await testContext.InstallAsync(TestHelpers.Manifest("a", ["b"]));
        var first = await testContext.Registry.DisableAsync("a", null, cancellationToken);

        var chain = await testContext.Registry.DisableAsync("b", new FurionDisableOptions { Cascade = true }, cancellationToken);

        await Assert.That(first.Select(record => record.PluginId)).IsEquivalentTo(["a"], CollectionOrdering.Matching);
        await Assert.That(chain.Select(record => record.PluginId)).IsEquivalentTo(["b"], CollectionOrdering.Matching);
        await Assert.That(chain).All(record => record.State == FurionPluginState.Disabled);
        await Assert.That(testContext.Registry.Find("a")!.State).IsEqualTo(FurionPluginState.Disabled);
    }

    /// <summary>
    /// 验证安装含穿越条目的包时异常经最终化清理后传播
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallAsync_TraversalEntry_PropagatesAndKeepsRegistryUsable(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        using var package = TestHelpers.Package(("furion-plugin.json", """{ "id": "demo", "name": "演示", "version": "1.0.0", "entry": "demo.dll" }"""), ("../evil.txt", "x"));

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(package, null, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        await Assert.That(testContext.Registry.IsInstalled("demo")).IsFalse();

        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        await Assert.That(testContext.Registry.IsInstalled("demo")).IsTrue();
    }

    /// <summary>
    /// 验证双禁用依赖自动启用链中已启用依赖被跳过
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallAsync_TwoDisabledDependencies_SkipsAlreadyEnabledInChain(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("c"));
        await testContext.InstallAsync(TestHelpers.Manifest("b", ["c"]));
        await testContext.Registry.DisableAsync("c", new FurionDisableOptions { Cascade = true }, cancellationToken);

        var chain = await testContext.InstallAsync(TestHelpers.Manifest("a", ["b", "c"]));

        await Assert.That(chain.Select(record => record.PluginId)).IsEquivalentTo(["c", "b", "a"], CollectionOrdering.Matching);
        await Assert.That(chain).All(record => record.State == FurionPluginState.Enabled);
    }

    /// <summary>
    /// 验证安装时依赖启用取消异常经最终化清理后传播
    /// </summary>
    [Test]
    public async Task InstallAsync_DependencyEnableCanceled_PropagatesOperationCanceled()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b"), new FurionInstallOptions { ActivateAfterInstall = false });
        testContext.Host.ActivateError = new OperationCanceledException();

        await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest("a", ["b"]))).Throws<OperationCanceledException>();

        testContext.Host.ActivateError = null;
        await testContext.InstallAsync(TestHelpers.Manifest("a", ["b"]));
        await Assert.That(testContext.Registry.Find("a")!.State).IsEqualTo(FurionPluginState.Enabled);
    }

    /// <summary>
    /// 验证系统级插件卸载需显式确认
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UninstallAsync_SystemPlugin_RequiresAllowSystem(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("furion-demo", system: true), new FurionInstallOptions { ActivateAfterInstall = true, ChannelTrusted = true });

        var exception = (await Assert.That(async () => await testContext.Registry.UninstallAsync("furion-demo", null, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.system_protected");
        await Assert.That(testContext.Registry.IsInstalled("furion-demo")).IsTrue();

        await testContext.Registry.UninstallAsync("furion-demo", new FurionUninstallOptions { AllowSystem = true }, cancellationToken);
        await Assert.That(testContext.Registry.IsInstalled("furion-demo")).IsFalse();
    }

    /// <summary>
    /// 验证系统级插件禁用需显式确认
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisableAsync_SystemPlugin_RequiresAllowSystem(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("furion-demo", system: true), new FurionInstallOptions { ActivateAfterInstall = true, ChannelTrusted = true });

        var exception = (await Assert.That(async () => await testContext.Registry.DisableAsync("furion-demo", null, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.system_protected");

        var chain = await testContext.Registry.DisableAsync("furion-demo", new FurionDisableOptions { AllowSystem = true }, cancellationToken);
        await Assert.That((await Assert.That(chain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Disabled);
    }

    /// <summary>
    /// 验证系统插件被级联卸载时仍需显式确认
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UninstallAsync_SystemDependentWithoutAllowSystem_Throws(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"), new FurionInstallOptions { ActivateAfterInstall = false });
        await testContext.InstallAsync(TestHelpers.Manifest("furion-system", ["demo"], system: true), new FurionInstallOptions { ActivateAfterInstall = false, ChannelTrusted = true });

        var exception = (await Assert.That(async () => await testContext.Registry.UninstallAsync("demo", new FurionUninstallOptions { Cascade = true }, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.system_protected");
        await Assert.That(testContext.Registry.IsInstalled("furion-system")).IsTrue();

        await testContext.Registry.UninstallAsync("demo", new FurionUninstallOptions { Cascade = true, AllowSystem = true }, cancellationToken);
        await Assert.That(testContext.Registry.IsInstalled("furion-system")).IsFalse();
        await Assert.That(testContext.Registry.IsInstalled("demo")).IsFalse();
    }

    /// <summary>
    /// 验证系统插件被级联禁用时仍需显式确认
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisableAsync_SystemDependentWithoutAllowSystem_Throws(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"), new FurionInstallOptions { ActivateAfterInstall = false });
        await testContext.InstallAsync(TestHelpers.Manifest("furion-system", ["demo"], system: true), new FurionInstallOptions { ChannelTrusted = true, ActivateAfterInstall = false });

        var exception = (await Assert.That(async () => await testContext.Registry.DisableAsync("demo", new FurionDisableOptions { Cascade = true }, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.system_protected");
        await Assert.That(testContext.Registry.IsInstalled("furion-system")).IsTrue();

        var chain = await testContext.Registry.DisableAsync("demo", new FurionDisableOptions { Cascade = true, AllowSystem = true }, cancellationToken);
        await Assert.That(chain.Select(record => record.PluginId)).IsEquivalentTo(["furion-system", "demo"], CollectionOrdering.Matching);
        await Assert.That(testContext.Registry.Find("furion-system")!.State).IsEqualTo(FurionPluginState.Disabled);
    }

    /// <summary>
    /// 验证替换已安装系统插件需显式确认
    /// </summary>
    [Test]
    public async Task InstallAsync_ReplaceSystemPluginWithoutAllowSystem_Throws()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("furion-demo", system: true), new FurionInstallOptions { ChannelTrusted = true, ActivateAfterInstall = false });

        var exception = (await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest("furion-demo", version: "2.0.0", system: true), new FurionInstallOptions { ReplaceExisting = true, ChannelTrusted = true, ActivateAfterInstall = false })).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.system_protected");
        await Assert.That(testContext.Registry.Find("furion-demo")!.Manifest.Version.ToString()).IsEqualTo("1.0.0");

        await testContext.InstallAsync(TestHelpers.Manifest("furion-demo", version: "2.0.0", system: true), new FurionInstallOptions { ReplaceExisting = true, ChannelTrusted = true, ActivateAfterInstall = false, AllowSystem = true });
        await Assert.That(testContext.Registry.Find("furion-demo")!.Manifest.Version.ToString()).IsEqualTo("2.0.0");
    }

    /// <summary>
    /// 验证升级已安装系统插件需显式确认
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UpgradeAsync_SystemPluginWithoutAllowSystem_Throws(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("furion-demo", system: true), new FurionInstallOptions { ChannelTrusted = true, ActivateAfterInstall = false });

        await using var deniedPackage = TestHelpers.PackageWithManifest(TestHelpers.Manifest("furion-demo", version: "2.0.0", system: true));
        var exception = (await Assert.That(async () => await testContext.Registry.UpgradeAsync(deniedPackage, new FurionInstallOptions { ChannelTrusted = true }, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.system_protected");
        await Assert.That(testContext.Registry.Find("furion-demo")!.Manifest.Version.ToString()).IsEqualTo("1.0.0");

        await using var allowedPackage = TestHelpers.PackageWithManifest(TestHelpers.Manifest("furion-demo", version: "2.0.0", system: true));
        await testContext.Registry.UpgradeAsync(allowedPackage, new FurionInstallOptions { ChannelTrusted = true, AllowSystem = true }, cancellationToken);
        await Assert.That(testContext.Registry.Find("furion-demo")!.Manifest.Version.ToString()).IsEqualTo("2.0.0");
    }

    /// <summary>
    /// 验证卸载文件删除失败时逻辑卸载完成且异常被隔离
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UninstallAsync_FileDeletionFailure_CompletesLogicalUninstall(CancellationToken cancellationToken)
    {
        var failingStorage = new FailingDeleteStorage(new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory()));
        using var testContext = new RegistryTestContext(storage: failingStorage);
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        var events = new List<FurionPluginUninstalledEvent>();
        testContext.Bus.Subscribe<FurionPluginUninstalledEvent>((e, _) => { events.Add(e); return Task.CompletedTask; }, "test");

        var chain = await testContext.Registry.UninstallAsync("demo", new FurionUninstallOptions { RemoveData = true }, cancellationToken);

        await Assert.That((await Assert.That(chain).HasSingleItem())!.PluginId).IsEqualTo("demo");
        await Assert.That(testContext.Registry.IsInstalled("demo")).IsFalse();
        await Assert.That((await Assert.That(events).HasSingleItem())!.PluginId).IsEqualTo("demo");
        await Assert.That((await Assert.That(events).HasSingleItem())!.RemoveData).IsTrue();
    }

    /// <summary>
    /// 验证卸载后后台回收遇到取消时逻辑卸载已完成并延期清理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UninstallAsync_FileDeletionCanceled_CompletesLogicalUninstallAndDefersCleanup(CancellationToken cancellationToken)
    {
        var failingStorage = new FailingDeleteStorage(new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory()), new OperationCanceledException());
        using var testContext = new RegistryTestContext(storage: failingStorage);
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));

        await testContext.Registry.UninstallAsync("demo", null, cancellationToken);
        await testContext.Registry.DrainReclamationsAsync("demo", cancellationToken);

        await Assert.That(testContext.Registry.IsInstalled("demo")).IsFalse();
        await Assert.That(testContext.Registry.PendingCleanup).Contains("demo");
    }

    /// <summary>
    /// 验证存在待清理残留时重新安装不会再次申请变更锁而失败
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallAsync_WithDeferredCleanup_ReinstallsWithoutReentrancyFailure(CancellationToken cancellationToken)
    {
        var root = TestHelpers.CreateTempDirectory();
        using var testContext = new RegistryTestContext(
            storage: new FailingDeleteStorage(new TestHelpers.FakeEnvironment(root)),
            tempDirectory: root);
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));

        await testContext.Registry.UninstallAsync("demo", null, cancellationToken);
        await testContext.Registry.DrainReclamationsAsync("demo", cancellationToken);
        await Assert.That(testContext.Registry.PendingCleanup).Contains("demo");

        var chain = await testContext.InstallAsync(TestHelpers.Manifest("demo"));

        await Assert.That((await Assert.That(chain).HasSingleItem())!.PluginId).IsEqualTo("demo");
        await Assert.That(testContext.Registry.IsInstalled("demo")).IsTrue();
    }

    /// <summary>
    /// 验证依赖链中途失败时整体回滚
    /// </summary>
    [Test]
    public async Task InstallAsync_DepChainFailure_RollsBackEverything()
    {
        using var testContext = new RegistryTestContext(withCatalog: true);
        testContext.Catalog.Add("b", TestHelpers.Manifest("b", ["c"]));
        testContext.Catalog.Add("c", () => TestHelpers.Package(("furion-plugin.json", """{ "id": "c", "name": "c", "version": "1.0.0", "entry": "c.dll" }"""), ("../evil.txt", "x")));

        var exception = (await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest("a", ["b"]))).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");

        await Assert.That(testContext.Registry.Installed).IsEmpty();
        await Assert.That(Directory.Exists(testContext.Storage.GetInstallPath("b"))).IsFalse();
        await Assert.That(Directory.Exists(testContext.Storage.GetInstallPath("c"))).IsFalse();
        await Assert.That(Directory.Exists(testContext.Storage.GetInstallPath("a"))).IsFalse();
    }

    /// <summary>
    /// 验证升级解包失败时字节级恢复旧版本
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallAsync_UpgradeStageFailure_RestoresOldVersion(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo", version: "1.0.0"));
        var installPath = testContext.Storage.GetInstallPath("demo");
        using var upgrade = TestHelpers.Package(("furion-plugin.json", """{ "id": "demo", "name": "demo", "version": "2.0.0", "entry": "demo.dll" }"""), ("../evil.txt", "x"));

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(upgrade, null, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");

        var restored = testContext.Registry.Find("demo")!;
        await Assert.That(restored.Manifest.Version).IsEqualTo("1.0.0");
        await Assert.That(Directory.Exists(installPath)).IsTrue();
        await Assert.That(testContext.Registry.Installed).HasSingleItem();
    }

    /// <summary>
    /// 验证安装失败时自动启用的依赖恢复先前状态
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallAsync_AutoEnableRollback_RestoresDependencyState(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b"), new FurionInstallOptions { ActivateAfterInstall = false });
        using var failing = TestHelpers.Package(("furion-plugin.json", """{ "id": "a", "name": "a", "version": "1.0.0", "entry": "a.dll", "dependencies": ["b"] }"""), ("../evil.txt", "x"));

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(failing, null, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");

        await Assert.That(testContext.Registry.Find("b")!.State).IsEqualTo(FurionPluginState.Installed);
        await Assert.That(testContext.Registry.IsInstalled("a")).IsFalse();
    }

    /// <summary>
    /// 验证回滚动作失败时记录日志并重抛原异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallAsync_RollbackActionFailure_LogsAndRethrowsOriginal(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b"), new FurionInstallOptions { ActivateAfterInstall = false });
        testContext.Host.DeactivateError = new InvalidOperationException("deactivate boom");
        using var package = TestHelpers.Package(("furion-plugin.json", """{ "id": "a", "name": "a", "version": "1.0.0", "entry": "a.dll", "dependencies": ["b"] }"""), ("../evil.txt", "x"));

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(package, null, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");

        await Assert.That(testContext.Registry.IsInstalled("a")).IsFalse();
    }

    /// <summary>
    /// 验证升级时备份丢弃失败仅记录日志不中断安装
    /// </summary>
    [Test]
    public async Task InstallAsync_ReplaceDiscardFailure_Succeeds()
    {
        using var testContext = new RegistryTestContext(storage: new FailingDeleteStorage(new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory()), discardError: new UnauthorizedAccessException("locked")));
        await testContext.InstallAsync(TestHelpers.Manifest("a", version: "1.0.0"), new FurionInstallOptions { ActivateAfterInstall = false });
        await testContext.InstallAsync(TestHelpers.Manifest("a", version: "2.0.0"), new FurionInstallOptions { ActivateAfterInstall = false, ReplaceExisting = true });

        await Assert.That(testContext.Registry.Find("a")!.Manifest.Version).IsEqualTo("2.0.0");
    }

    /// <summary>
    /// 验证升级时备份丢弃 IO 失败仅记录日志不中断安装
    /// </summary>
    [Test]
    public async Task InstallAsync_ReplaceDiscardIoFailure_Succeeds()
    {
        using var testContext = new RegistryTestContext(storage: new FailingDeleteStorage(new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory()), discardError: new IOException("locked")));
        await testContext.InstallAsync(TestHelpers.Manifest("a", version: "1.0.0"), new FurionInstallOptions { ActivateAfterInstall = false });
        await testContext.InstallAsync(TestHelpers.Manifest("a", version: "2.0.0"), new FurionInstallOptions { ActivateAfterInstall = false, ReplaceExisting = true });

        await Assert.That(testContext.Registry.Find("a")!.Manifest.Version).IsEqualTo("2.0.0");
    }

    /// <summary>
    /// 验证回滚动作被取消时仍抛出原始安装错误并记录回滚失败
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallAsync_RollbackCanceled_ThrowsInstallError(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("b"), new FurionInstallOptions { ActivateAfterInstall = false });
        testContext.Host.DeactivateError = new OperationCanceledException();
        using var package = TestHelpers.Package(("furion-plugin.json", """{ "id": "a", "name": "a", "version": "1.0.0", "entry": "a.dll", "dependencies": ["b"] }"""), ("../evil.txt", "x"));

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(package, null, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Message).Contains("evil.txt");
    }

    /// <summary>
    /// 验证无回滚动作注册的失败路径正常收尾
    /// </summary>
    [Test]
    public async Task InstallAsync_FailureWithoutRollbacks_CompletesCleanly()
    {
        using var testContext = new RegistryTestContext();

        var exception = (await Assert.That(async () => await testContext.InstallAsync(TestHelpers.Manifest("a", ["ghost"]))).ThrowsExactly<FurionPluginDependencyException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.missing");

        await Assert.That(testContext.Registry.Installed).IsEmpty();
    }

    /// <summary>
    /// 验证安装写入完整性表且激活校验通过
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_WritesIntegrityTable_AndActivationVerifies(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var package = TestHelpers.Package(("furion-plugin.json", """{ "id": "demo", "name": "demo", "version": "1.0.0", "entry": "demo.dll", "entry": "demo.dll" }"""), ("demo.dll", "fake-dll"));

        var chain = await testContext.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
        var table = FurionPackageIntegrity.Load(testContext.Options, new TestHelpers.FakeEnvironment(testContext.TempDirectory), "demo")!;
        await Assert.That(table).IsNotNull();
        await Assert.That(table["demo.dll"]).IsEqualTo(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(record.InstallPath, "demo.dll")))));
        await Assert.That(table["furion-plugin.json"]).IsEqualTo(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(record.InstallPath, "furion-plugin.json")))));
    }

    /// <summary>
    /// 验证入口被篡改后默认严格策略拒绝激活并落 Failed 诊断
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Enable_TamperedEntry_StrictPolicyMarksFailed(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = TestHelpers.Manifest("demo", entry: "demo.dll");
        var chain = await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(manifest)), ("demo.dll", "fake-dll")), new FurionInstallOptions { ActivateAfterInstall = false }, cancellationToken);
        var installed = (await Assert.That(chain).HasSingleItem())!;
        File.WriteAllText(Path.Combine(installed.InstallPath, "demo.dll"), "tampered");

        var result = await testContext.Registry.EnableAsync("demo", cancellationToken);

        var record = (await Assert.That(result).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Failed);
        await Assert.That(record.Failure).Contains("integrity").WithComparison(StringComparison.OrdinalIgnoreCase);
        await Assert.That(testContext.Host.Activated).DoesNotContain("demo");
    }

    /// <summary>
    /// 验证关闭强制校验后篡改入口仅警告并继续激活
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Enable_TamperedEntry_LaxPolicyWarnsAndActivates(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        testContext.Options.PluginHost.RequirePackageIntegrity = false;
        var manifest = TestHelpers.Manifest("demo", entry: "demo.dll");
        var chain = await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(manifest)), ("demo.dll", "fake-dll")), new FurionInstallOptions { ActivateAfterInstall = false }, cancellationToken);
        var installed = (await Assert.That(chain).HasSingleItem())!;
        File.WriteAllText(Path.Combine(installed.InstallPath, "demo.dll"), "tampered");

        var result = await testContext.Registry.EnableAsync("demo", cancellationToken);

        var record = (await Assert.That(result).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(testContext.Host.Activated).Contains("demo");
    }

    /// <summary>
    /// 验证强制校验开启时完整性表缺失即拒绝激活
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Enable_MissingIntegrityTable_FailsClosed(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = TestHelpers.Manifest("demo", entry: "demo.dll");
        var chain = await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(manifest)), ("demo.dll", "fake-dll")), new FurionInstallOptions { ActivateAfterInstall = false }, cancellationToken);
        await Assert.That(chain).HasSingleItem();
        File.Delete(Path.Combine(testContext.TempDirectory, "furion-data", "integrity", "demo.json"));

        var result = await testContext.Registry.EnableAsync("demo", cancellationToken);

        var record = (await Assert.That(result).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Failed);
        await Assert.That(record.Failure).Contains("integrity").WithComparison(StringComparison.OrdinalIgnoreCase);
        await Assert.That(testContext.Host.Activated).DoesNotContain("demo");
    }

    /// <summary>
    /// 验证关闭强制校验后完整性表缺失仅警告并正常激活
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Enable_MissingIntegrityTable_LaxPolicyActivates(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        testContext.Options.PluginHost.RequirePackageIntegrity = false;
        var manifest = TestHelpers.Manifest("demo", entry: "demo.dll");
        var chain = await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(manifest)), ("demo.dll", "fake-dll")), new FurionInstallOptions { ActivateAfterInstall = false }, cancellationToken);
        await Assert.That(chain).HasSingleItem();
        File.Delete(Path.Combine(testContext.TempDirectory, "furion-data", "integrity", "demo.json"));

        var result = await testContext.Registry.EnableAsync("demo", cancellationToken);

        var record = (await Assert.That(result).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
    }

    /// <summary>
    /// 验证升级后完整性表被新包哈希替换
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Upgrade_ReplacesIntegrityTable(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var v1 = TestHelpers.Manifest("demo", version: "1.0.0", entry: "demo.dll");
        await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(v1)), ("demo.dll", "dll-v1")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        var v2 = TestHelpers.Manifest("demo", version: "2.0.0", entry: "demo.dll");

        var chain = await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(v2)), ("demo.dll", "dll-v2")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(record.Manifest.Version).IsEqualTo("2.0.0");
        var table = FurionPackageIntegrity.Load(testContext.Options, new TestHelpers.FakeEnvironment(testContext.TempDirectory), "demo")!;
        await Assert.That(table).IsNotNull();
        await Assert.That(table["demo.dll"]).IsEqualTo(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(record.InstallPath, "demo.dll")))));
    }

    /// <summary>
    /// 验证卸载移除完整性表
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_RemovesIntegrityTable(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("demo"));
        var tablePath = Path.Combine(testContext.TempDirectory, "furion-data", "integrity", "demo.json");
        await Assert.That(File.Exists(tablePath)).IsTrue();

        await testContext.Registry.UninstallAsync("demo", null, cancellationToken);

        await Assert.That(File.Exists(tablePath)).IsFalse();
    }

    /// <summary>
    /// 验证已签名包安装成功并如实标记
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_SignedPackage_VerifiesAndMarksSigned(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = TestHelpers.Manifest("demo", entry: "demo.dll");
        var signedJson = SignManifest(manifest, "dll-bytes", [("demo.dll", "dll-bytes")]);

        var chain = await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", signedJson), ("demo.dll", "dll-bytes")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(record.Signed).IsTrue();
        await Assert.That(record.Signature!.Signer).IsEqualTo("monksoul <monksoul@furion.net>");
    }

    /// <summary>
    /// 验证签名值被篡改拒绝安装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_TamperedSignatureValue_ThrowsAndRejects(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = TestHelpers.Manifest("demo", entry: "demo.dll");
        var node = JsonNode.Parse(SignManifest(manifest, "dll-bytes", [("demo.dll", "dll-bytes")]))!;
        node["signature"]!["value"] = "AQID";

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", node.ToJsonString()), ("demo.dll", "dll-bytes")), null, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.signature_invalid");
        await Assert.That(testContext.Registry.Installed).IsEmpty();
    }

    /// <summary>
    /// 验证清单内容被篡改拒绝安装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_TamperedManifest_ThrowsAndRejects(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = TestHelpers.Manifest("demo", entry: "demo.dll");
        var node = JsonNode.Parse(SignManifest(manifest, "dll-bytes", [("demo.dll", "dll-bytes")]))!;
        node["name"] = "evil";

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", node.ToJsonString()), ("demo.dll", "dll-bytes")), null, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.signature_invalid");
        await Assert.That(testContext.Registry.Installed).IsEmpty();
    }

    /// <summary>
    /// 验证未签名包安装成功并如实标记
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_UnsignedPackage_MarksUnsigned(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = TestHelpers.Manifest("demo", entry: "demo.dll");

        var chain = await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(manifest)), ("demo.dll", "dll")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(record.Signed).IsFalse();
        await Assert.That(record.Signature).IsNull();
    }

    /// <summary>
    /// 验证已签名前端型插件仅签清单载荷
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_SignedFrontendOnly_ManifestOnlyPayload(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = new FurionPluginManifest { Id = "fe-demo", Name = "fe-demo", Version = "1.0.0", Shape = FurionPluginShape.Frontend, Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" } };

        var chain = await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", SignManifest(manifest, null, [("wwwroot/index.html", "<html></html>")])), ("wwwroot/index.html", "<html></html>")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(record.Signed).IsTrue();
    }

    /// <summary>
    /// 验证已签名包缺失入口程序集拒绝安装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_SignedWithMissingEntry_ThrowsAndRejects(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = TestHelpers.Manifest("demo", entry: "demo.dll");

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", SignManifest(manifest, "dll-bytes", []))), null, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.signature_invalid");
        await Assert.That(exception.Message).Contains("not present");
        await Assert.That(testContext.Registry.Installed).IsEmpty();
    }

    /// <summary>
    /// 验证升级为未签名包后签名标记如实替换
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Upgrade_SignedToUnsigned_ReplacesSignature(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var v1 = TestHelpers.Manifest("demo", version: "1.0.0", entry: "demo.dll");
        await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", SignManifest(v1, "dll-v1", [("demo.dll", "dll-v1")])), ("demo.dll", "dll-v1")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        await Assert.That(testContext.Registry.Find("demo")!.Signed).IsTrue();
        var v2 = TestHelpers.Manifest("demo", version: "2.0.0", entry: "demo.dll");

        var chain = await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(v2)), ("demo.dll", "dll-v2")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var upgraded = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(upgraded.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(upgraded.Signed).IsFalse();
        await Assert.That(upgraded.Signature).IsNull();
    }

    /// <summary>
    /// 生成已签名清单 JSON
    /// </summary>
    /// <param name="manifest">插件清单</param>
    /// <param name="entryContent">入口程序集内容，空表示无入口载荷</param>
    /// <param name="packageFiles">包内除清单外的内容条目，计入包内容摘要</param>
    /// <returns>含签名对象的清单 JSON</returns>
    private static string SignManifest(FurionPluginManifest manifest, string? entryContent, (string Name, string Content)[] packageFiles)
    {
        using var rsa = RSA.Create(2048);
        var packageSha256 = TestHelpers.PackageDigest(packageFiles);
        var manifestNode = JsonNode.Parse(JsonSerializer.Serialize(manifest))!.AsObject();
        manifestNode["packageSha256"] = packageSha256;
        var canonical = s_signature.CreateCanonicalManifestJson(manifestNode.ToJsonString(), IFurionPackageSignature.CurrentVersion);
        string? entrySha = entryContent is null ? null : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(entryContent)));
        var payload = s_signature.CreateSignaturePayload(canonical, entrySha);
        var publicKey = rsa.ExportSubjectPublicKeyInfo();
        manifestNode["signature"] = JsonSerializer.SerializeToNode(new FurionPluginSignature
        {
            Algorithm = IFurionPackageSignature.AlgorithmName,
            Fingerprint = Convert.ToHexString(SHA256.HashData(publicKey)),
            Signer = "monksoul <monksoul@furion.net>",
            SignedAtUtc = DateTimeOffset.UtcNow,
            PublicKey = Convert.ToBase64String(publicKey),
            Value = Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(payload), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
        });
        return manifestNode.ToJsonString();
    }

    /// <summary>
    /// 第一次读取时主动卡住的假安装包流
    /// </summary>
    /// <remarks>
    /// 首次异步读取先点亮 Started 信号，再一直等 Release 放行。
    /// 测试用它确认安装流程停在读取包的阶段，放行后继续。
    /// </remarks>
    private sealed class GatedPackageStream : Stream
    {
        /// <summary>
        /// 放行信号
        /// </summary>
        private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// 复制已开始信号
        /// </summary>
        private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// 内层流
        /// </summary>
        private readonly Stream _inner;

        /// <summary>
        /// 初始化挂起包流
        /// </summary>
        /// <param name="inner">内层流</param>
        public GatedPackageStream(Stream inner) => _inner = inner;

        /// <summary>
        /// 复制已开始信号
        /// </summary>
        public Task Started => _started.Task;

        /// <inheritdoc />
        public override bool CanRead => _inner.CanRead;

        /// <inheritdoc />
        public override bool CanSeek => _inner.CanSeek;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => _inner.Length;

        /// <inheritdoc />
        public override long Position { get => _inner.Position; set => _inner.Position = value; }

        /// <summary>
        /// 放行读取
        /// </summary>
        public void Release() => _gate.TrySetResult();

        /// <inheritdoc />
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            _started.TrySetResult();
            await _gate.Task.WaitAsync(cancellationToken);
            return await _inner.ReadAsync(buffer, cancellationToken);
        }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);

        /// <inheritdoc />
        public override void Flush()
        {
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
