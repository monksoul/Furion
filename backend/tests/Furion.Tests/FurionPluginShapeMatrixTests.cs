// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 插件各形态与安装卸载边界测试
/// </summary>
/// <remarks>
/// 逐形态验证清单解析、安装、激活与卸载结果。
/// </remarks>
public sealed class FurionPluginShapeMatrixTests
{
    /// <summary>
    /// 验证运行时入口型插件的安装激活与卸载
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Shape_RuntimeEntry_InstallActivateUninstall(CancellationToken cancellationToken)
    {
        const string json = "{\"id\":\"shape-entry\",\"name\":\"shape-entry\",\"version\":\"1.0.0\",\"entry\":\"Shape.Entry.dll\"}";
        using var context = new RegistryTestContext();
        var manifest = FurionPluginManifestParser.Parse(json);

        var records = await context.Registry.InstallAsync(PackageFromJson(json), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var record = (await Assert.That(records).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(record.Entry).IsEqualTo("Shape.Entry.dll");
        await Assert.That(context.Host.Activated).Contains("shape-entry");
        await Assert.That(FurionPluginManifestParser.Validate(manifest)).IsEmpty();

        await context.Registry.UninstallAsync("shape-entry", cancellationToken: cancellationToken);

        await Assert.That(context.Registry.Installed).IsEmpty();
        await Assert.That(context.Host.Deactivated).Contains("shape-entry");
    }

    /// <summary>
    /// 验证纯前端型插件安装即激活且拒绝声明端点
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Shape_FrontendOnly_ActivatesWithoutRuntimeInstance(CancellationToken cancellationToken)
    {
        const string json = "{\"id\":\"shape-frontend\",\"name\":\"shape-frontend\",\"version\":\"1.0.0\",\"shape\":\"frontend\",\"frontend\":{\"path\":\"wwwroot\",\"entry\":\"index.html\"}}";
        using var context = new RegistryTestContext();

        var record = (await Assert.That(await context.Registry.InstallAsync(PackageFromJson(json), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken)).HasSingleItem())!;

        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(record.Entry).IsNull();
        await Assert.That(context.Host.Activated).IsEmpty();
        await Assert.That(context.Registry.IsActive("shape-frontend")).IsTrue();
        await Assert.That(string.Join(";", FurionPluginManifestParser.Validate(new FurionPluginManifest { Id = "shape-frontend", Name = "shape-frontend", Version = "1.0.0", Shape = FurionPluginShape.Frontend, Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/x", Text = "x" }] }))).Contains("endpoints");
    }

    /// <summary>
    /// 验证根前端型插件互斥占位
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Shape_RootMount_SecondOccupierRejected(CancellationToken cancellationToken)
    {
        const string first = "{\"id\":\"shape-root-a\",\"name\":\"shape-root-a\",\"version\":\"1.0.0\",\"shape\":\"frontend\",\"mountAt\":\"root\",\"frontend\":{\"path\":\"wwwroot\",\"entry\":\"index.html\"}}";
        const string second = "{\"id\":\"shape-root-b\",\"name\":\"shape-root-b\",\"version\":\"1.0.0\",\"shape\":\"frontend\",\"mountAt\":\"root\",\"frontend\":{\"path\":\"wwwroot\",\"entry\":\"index.html\"}}";
        using var context = new RegistryTestContext();
        await context.Registry.InstallAsync(PackageFromJson(first), new FurionInstallOptions { ActivateAfterInstall = true, ChannelTrusted = true }, cancellationToken);

        var exception = (await Assert.That(async () => await context.Registry.InstallAsync(PackageFromJson(second), new FurionInstallOptions { ActivateAfterInstall = true, ChannelTrusted = true }, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.root_mount_occupied");
        await Assert.That(exception.Message).Contains("shape-root-a");
    }

    /// <summary>
    /// 验证进程型根站点与根前端型共用同一个占位槽
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Shape_RootMount_ProcessAndFrontendShareSlot(CancellationToken cancellationToken)
    {
        const string frontend = "{\"id\":\"shape-root-front\",\"name\":\"shape-root-front\",\"version\":\"1.0.0\",\"shape\":\"frontend\",\"mountAt\":\"root\",\"frontend\":{\"path\":\"wwwroot\",\"entry\":\"index.html\"}}";
        const string process = "{\"id\":\"shape-root-process\",\"name\":\"shape-root-process\",\"version\":\"1.0.0\",\"shape\":\"process\",\"mountAt\":\"root\",\"process\":{\"command\":[\"dotnet\",\"Demo.dll\"]}}";
        using var context = new RegistryTestContext();
        await context.Registry.InstallAsync(PackageFromJson(frontend), new FurionInstallOptions { ActivateAfterInstall = true, ChannelTrusted = true }, cancellationToken);

        var exception = (await Assert.That(async () => await context.Registry.InstallAsync(PackageFromJson(process), new FurionInstallOptions { ActivateAfterInstall = true, ChannelTrusted = true }, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.root_mount_occupied");
        await Assert.That(exception.Message).Contains("shape-root-front");
    }

    /// <summary>
    /// 验证契约共享型插件的契约登记随启用与禁用变化
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Shape_Contracts_RegistrationFollowsEnableAndDisable(CancellationToken cancellationToken)
    {
        const string json = "{\"id\":\"shape-contracts\",\"name\":\"shape-contracts\",\"version\":\"1.0.0\",\"entry\":\"Shape.Contracts.dll\",\"sharedContracts\":[\"Shape.Contracts\"]}";
        using var context = new RegistryTestContext();

        await context.Registry.InstallAsync(PackageFromJson(json), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        await Assert.That(FurionSharedContracts.Contains("Shape.Contracts")).IsTrue();

        await context.Registry.DisableAsync("shape-contracts", cancellationToken: cancellationToken);
        await Assert.That(FurionSharedContracts.Contains("Shape.Contracts")).IsFalse();

        await context.Registry.EnableAsync("shape-contracts", cancellationToken);
        await Assert.That(FurionSharedContracts.Contains("Shape.Contracts")).IsTrue();

        await context.Registry.UninstallAsync("shape-contracts", cancellationToken: cancellationToken);
        await Assert.That(context.Registry.Installed).IsEmpty();
    }

    /// <summary>
    /// 验证进程内插件缺少入口程序集时安装被拒
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Shape_MissingEntry_InProcessRejected(CancellationToken cancellationToken)
    {
        const string json = "{\"id\":\"shape-no-entry\",\"name\":\"shape-no-entry\",\"version\":\"1.0.0\"}";
        using var context = new RegistryTestContext();

        var exception = (await Assert.That(async () => await context.Registry.InstallAsync(PackageFromJson(json), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");
        await Assert.That((IReadOnlyList<string>)exception.Details!).Contains(detail => detail.Contains("must declare 'entry'", StringComparison.Ordinal));
        await Assert.That(context.Registry.Installed).IsEmpty();
    }

    /// <summary>
    /// 验证进程型插件与纯前端型插件都不要求入口程序集
    /// </summary>
    [Test]
    public async Task Shape_ProcessAndFrontendOnly_DoNotRequireEntry()
    {
        var process = new FurionPluginManifest
        {
            Id = "shape-process",
            Name = "shape-process",
            Version = "1.0.0",
            Shape = FurionPluginShape.Process,
            Process = new FurionPluginProcess { Command = ["demo"] }
        };
        await Assert.That(FurionPluginManifestParser.Validate(process)).DoesNotContain(error => error.Contains("must declare 'entry'"));

        var frontendOnly = new FurionPluginManifest
        {
            Id = "shape-frontend",
            Name = "shape-frontend",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        await Assert.That(FurionPluginManifestParser.Validate(frontendOnly)).DoesNotContain(error => error.Contains("must declare 'entry'"));
    }

    /// <summary>
    /// 验证声明式静态内容型插件的文件端点必须命中包内文件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Shape_StaticContent_FileEndpointRequiresPackageFile(CancellationToken cancellationToken)
    {
        const string json = "{\"id\":\"shape-content\",\"name\":\"shape-content\",\"version\":\"1.0.0\",\"entry\":\"Shape.Content.dll\",\"endpoints\":[{\"method\":\"GET\",\"path\":\"/motd\",\"text\":\"hello\",\"anonymous\":true},{\"method\":\"GET\",\"path\":\"/notice\",\"file\":\"assets/notice.txt\",\"anonymous\":true}]}";
        using var context = new RegistryTestContext();

        var missing = (await Assert.That(async () => await context.Registry.InstallAsync(PackageFromJson(json), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(missing.Code).IsEqualTo("plugin.package.invalid");

        var record = (await Assert.That(await context.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", json), ("Shape.Content.dll", "stub"), ("assets/notice.txt", "notice")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken)).HasSingleItem())!;
        await Assert.That(record.Manifest.Endpoints).Count().IsEqualTo(2);
    }

    /// <summary>
    /// 验证中间件型插件安装即激活且不登记待重启
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Shape_Middleware_ActivatesImmediately(CancellationToken cancellationToken)
    {
        const string json = "{\"id\":\"shape-middleware\",\"name\":\"shape-middleware\",\"version\":\"1.0.0\",\"entry\":\"Shape.Middleware.dll\"}";
        using var context = new RegistryTestContext();

        var record = (await Assert.That(await context.Registry.InstallAsync(PackageFromJson(json), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken)).HasSingleItem())!;

        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(context.Host.Activated).Contains("shape-middleware");
        await Assert.That(context.Ledger.GetRestarts()).DoesNotContain(entry => entry.PluginId == "shape-middleware");
    }

    /// <summary>
    /// 验证清单声明 <c>menus</c> 字段时按根级未知字段拒绝
    /// </summary>
    /// <remarks>
    /// 菜单只由插件前端经 <c>context.nav.registerMenu</c> 注册，不是清单字段。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Shape_MenusField_IsNotDeclarable(CancellationToken cancellationToken)
    {
        const string json = "{\"id\":\"shape-menu\",\"name\":\"shape-menu\",\"version\":\"1.0.0\",\"entry\":\"Shape.Menu.dll\",\"menus\":[{\"id\":\"m1\",\"href\":\"/shape\",\"label\":\"shape\"}]}";
        using var context = new RegistryTestContext();

        var exception = (await Assert.That(async () => await context.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", json)), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
        await Assert.That(context.Registry.Installed).IsEmpty();
    }

    /// <summary>
    /// 验证同一插件三轮安装卸载后零残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Boundary_ReinstallCycle_LeavesNoResidue(CancellationToken cancellationToken)
    {
        const string json = "{\"id\":\"shape-cycle\",\"name\":\"shape-cycle\",\"version\":\"1.0.0\",\"entry\":\"Shape.Cycle.dll\"}";
        using var context = new RegistryTestContext();
        var installPath = context.Storage.GetInstallPath("shape-cycle");

        for (var round = 0; round < 3; round++)
        {
            var record = (await Assert.That(await context.Registry.InstallAsync(PackageFromJson(json), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken)).HasSingleItem())!;
            await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
            await Assert.That(Directory.Exists(installPath)).IsTrue();

            await context.Registry.UninstallAsync("shape-cycle", cancellationToken: cancellationToken);
            await context.Registry.DrainReclamationsAsync("shape-cycle", cancellationToken);

            await Assert.That(context.Registry.Installed).IsEmpty();
            await Assert.That(context.Registry.IsActive("shape-cycle")).IsFalse();
            await Assert.That(Directory.Exists(installPath)).IsFalse();
        }

        await Assert.That(context.Host.Activated).Count().IsEqualTo(3);
        await Assert.That(context.Host.Deactivated).Count().IsEqualTo(3);
        await Assert.That(context.Ledger.GetCleanups()).IsEmpty();
    }

    /// <summary>
    /// 验证升级与降级策略及往返重装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Boundary_UpgradeDowngradeUpgrade_RespectsPolicy(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext();
        await context.Registry.InstallAsync(PackageFromJson(VersionedJson("2.0.0")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var denied = (await Assert.That(async () => await context.Registry.InstallAsync(PackageFromJson(VersionedJson("1.0.0")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(denied.Code).IsEqualTo("plugin.downgrade_denied");
        await Assert.That(context.Registry.Find("shape-version")!.Manifest.Version).IsEqualTo("2.0.0");

        var downgraded = (await Assert.That(await context.Registry.InstallAsync(PackageFromJson(VersionedJson("1.0.0")), new FurionInstallOptions { ActivateAfterInstall = true, AllowDowngrade = true }, cancellationToken)).HasSingleItem())!;
        await Assert.That(downgraded.Manifest.Version).IsEqualTo("1.0.0");

        var upgraded = (await Assert.That(await context.Registry.InstallAsync(PackageFromJson(VersionedJson("3.0.0")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken)).HasSingleItem())!;
        await Assert.That(upgraded.Manifest.Version).IsEqualTo("3.0.0");
        await Assert.That(upgraded.State).IsEqualTo(FurionPluginState.Enabled);
    }

    /// <summary>
    /// 构建含清单的插件包
    /// </summary>
    /// <param name="json">清单 JSON</param>
    /// <returns>包流</returns>
    private static MemoryStream PackageFromJson(string json)
    {
        var entries = new List<(string, string)> { ("furion-plugin.json", json) };
        var entry = FurionPluginManifestParser.Parse(json).Entry;
        if (entry is not null)
        {
            entries.Add((entry, "stub"));
        }

        return TestHelpers.Package([.. entries]);
    }

    /// <summary>
    /// 构建指定版本的清单 JSON
    /// </summary>
    /// <param name="version">版本</param>
    /// <returns>清单 JSON</returns>
    private static string VersionedJson(string version) => "{\"id\":\"shape-version\",\"name\":\"shape-version\",\"version\":\"" + version + "\",\"entry\":\"Shape.Version.dll\"}";
}
