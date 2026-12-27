// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Health;
using Furion.Hosting;
using Furion.Plugins.Dependency;
using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Manifest;
using Furion.Plugins.Manifest.Localization;
using Furion.Plugins.Packaging;
using Furion.Plugins.Registry;
using Furion.Plugins.Residue;
using Furion.Plugins.Scope;
using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Claims;
using System.Security.Principal;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 插件管理控制器测试
/// </summary>
public sealed class FurionSandboxPluginsControllerTests
{
    /// <summary>
    /// 验证上传暂存文件写入期间不对其他账号开放
    /// </summary>
    /// <remarks>
    /// Windows 校验 ACL 已断开继承。
    /// Unix 校验属主读写模式。
    /// </remarks>
    [Test]
    public async Task UploadSpoolFile_IsOwnerOnlyDuringWrite()
    {
        await using var stream = PluginsController.CreateSpoolStream(out var path);
        await Assert.That(stream.CanWrite).IsTrue().Because("the spool stream must be writable for the upload body");
        if (OperatingSystem.IsWindows())
        {
            await AssertWindowsOwnerOnlyDaclAsync(path);
        }
        else
        {
            await Assert.That(File.GetUnixFileMode(path)).IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    /// <summary>
    /// 验证残留状态映射
    /// </summary>
    [Test]
    public async Task Residue_UnknownStatus_IsMappedToUnknownNotClean()
    {
        var statuses = new[]
        {
            (FurionPluginResidueStatus.Clean, "clean"),
            (FurionPluginResidueStatus.RestartPending, "restart-pending"),
            (FurionPluginResidueStatus.LeakSuspected, "leak-suspected"),
            (FurionPluginResidueStatus.NoLoadContext, "no-load-context"),
            (FurionPluginResidueStatus.Unknown, "unknown"),
            ((FurionPluginResidueStatus)999, "unknown")
        };
        foreach (var (status, expected) in statuses)
        {
            var report = new FurionPluginResidueReport("demo", status, DateTimeOffset.UnixEpoch, loadContextReclaimed: false);
            var controller = new PluginsController(
                new StubPluginAdministration { RunningRecords = [], ResidueReports = [report] },
                new StubManifestLocalizer(),
                new StubHttpContextAccessor());

            var result = controller.Residue();

            var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value)
                .IsTypeOf<FurionSandboxResidueRow[]>())!;
            await Assert.That(body[0].Status).IsEqualTo(expected);
        }
    }

    /// <summary>
    /// 校验 Windows 暂存文件访问规则
    /// </summary>
    /// <remarks>
    /// 继承规则已断开。
    /// 访问规则不含 <c>Users</c> 与 <c>Everyone</c>，且含当前账号。
    /// </remarks>
    /// <param name="path">暂存文件路径</param>
    [SupportedOSPlatform("windows")]
    private static async Task AssertWindowsOwnerOnlyDaclAsync(string path)
    {
        var security = new FileInfo(path).GetAccessControl();
        var identities = security
            .GetAccessRules(includeExplicit: true, includeInherited: false, targetType: typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Select(rule => (SecurityIdentifier)rule.IdentityReference)
            .ToArray();

        await Assert.That(security.AreAccessRulesProtected).IsTrue().Because("inherited access rules must be removed from the upload spool file");
        await Assert.That(identities).DoesNotContain(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null));
        await Assert.That(identities).DoesNotContain(new SecurityIdentifier(WellKnownSidType.WorldSid, null));
        await Assert.That(identities).Contains(WindowsIdentity.GetCurrent().User!);
    }

    /// <summary>
    /// 验证无受信作者权限时不能禁用系统插件
    /// </summary>
    /// <remarks>
    /// 停用系统级插件必须另有受信作者权限，确认系统参数不能替代。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Disable_SystemPlugin_RequiresTrustPermission(CancellationToken cancellationToken)
    {
        var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity());
        var controller = new PluginsController(new StubPluginAdministration { RunningRecords = [] }, new StubManifestLocalizer(), accessor);

        var result = await controller.Disable("furion-identity", confirmSystem: true, cancellationToken: cancellationToken);

        await Assert.That(result).IsTypeOf<StatusCodeResult>();
        await Assert.That(((StatusCodeResult)result).StatusCode).IsEqualTo(StatusCodes.Status403Forbidden);
    }

    /// <summary>
    /// 验证禁用插件可级联处理依赖者
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Disable_CascadeQuery_PassesCascadeOption(CancellationToken cancellationToken)
    {
        var manifest = new FurionPluginManifest { Id = "demo-plugin", Name = "Demo", Version = "1.0.0" };
        var record = MakeRecord("demo-plugin", manifest, FurionPluginState.Enabled);
        var administration = new StubPluginAdministration { RunningRecords = [record] };
        var controller = new PluginsController(administration, new StubManifestLocalizer(), new StubHttpContextAccessor());

        _ = await controller.Disable("demo-plugin", confirmSystem: false, cascade: true, cancellationToken: cancellationToken);

        await Assert.That(administration.LastDisableOptions).IsNotNull();
        await Assert.That(administration.LastDisableOptions!.Cascade).IsTrue();
    }

    /// <summary>
    /// 验证禁用插件默认不级联处理依赖者
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Disable_DefaultCascadeQuery_DoesNotCascade(CancellationToken cancellationToken)
    {
        var parameter = typeof(PluginsController).GetMethod(nameof(PluginsController.Disable))!
            .GetParameters().Single(candidate => candidate.Name == "cascade");

        await Assert.That(parameter.HasDefaultValue).IsTrue();
        await Assert.That((bool)parameter.DefaultValue!).IsFalse();
    }

    /// <summary>
    /// 验证禁用插件不返回公开地址
    /// </summary>
    [Test]
    public async Task AdminSurface_DisabledPlugin_PublicPathIsNull()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "disabled-demo",
            Name = "Disabled Demo",
            Version = "1.0.0",
            Icon = "assets/icon.svg",
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        var record = MakeRecord("disabled-demo", manifest, FurionPluginState.Disabled);
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [record] },
            new StubManifestLocalizer(),
            new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() });

        var result = controller.List();

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginListResult>())!;
        await Assert.That(body.Items).HasSingleItem();
        await Assert.That(body.Items[0].PublicPath).IsNull()
            .Because("a disabled plugin has no public mount address.");
        await Assert.That(body.Items[0].IconUrl).IsEqualTo("/furion/plugins/disabled-demo/icon")
            .Because("a disabled plugin still exposes its icon.");
    }

    /// <summary>
    /// 验证列表按 <c>Accept-Language</c> 解析本地化清单
    /// </summary>
    [Test]
    public async Task List_PassesAcceptLanguageToManifestLocalizer()
    {
        var manifest = new FurionPluginManifest { Id = "demo-plugin", Name = "Demo", Version = "1.0.0" };
        var record = MakeRecord("demo-plugin", manifest, FurionPluginState.Enabled);
        var localizer = new StubManifestLocalizer();
        var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.Request.Headers.AcceptLanguage = "zh-CN,zh;q=0.9";
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [record] },
            localizer,
            accessor);

        var result = controller.List();

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginListResult>())!;
        await Assert.That(body.Items).HasSingleItem();
        await Assert.That(localizer.LastCulture).IsEqualTo("zh-CN");
    }

    /// <summary>
    /// 验证 <c>culture</c> 查询参数优先于请求头
    /// </summary>
    [Test]
    public async Task List_CultureQueryOverridesAcceptLanguage()
    {
        var manifest = new FurionPluginManifest { Id = "demo-plugin", Name = "Demo", Version = "1.0.0" };
        var record = MakeRecord("demo-plugin", manifest, FurionPluginState.Enabled);
        var localizer = new StubManifestLocalizer();
        var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.Request.QueryString = new QueryString("?culture=zh-CN");
        accessor.HttpContext.Request.Headers.AcceptLanguage = "en-US";
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [record] },
            localizer,
            accessor);

        _ = controller.List();

        await Assert.That(localizer.LastCulture).IsEqualTo("zh-CN");
    }

    /// <summary>
    /// 验证 <c>ui-culture</c> 查询参数可作为语言别名
    /// </summary>
    [Test]
    public async Task List_UiCultureQueryIsSupported()
    {
        var manifest = new FurionPluginManifest { Id = "demo-plugin", Name = "Demo", Version = "1.0.0" };
        var record = MakeRecord("demo-plugin", manifest, FurionPluginState.Enabled);
        var localizer = new StubManifestLocalizer();
        var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.Request.QueryString = new QueryString("?ui-culture=fr-FR");
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [record] },
            localizer,
            accessor);

        _ = controller.List();

        await Assert.That(localizer.LastCulture).IsEqualTo("fr-FR");
    }

    /// <summary>
    /// 验证非法 <c>culture</c> 查询参数回退到请求头
    /// </summary>
    [Test]
    public async Task List_InvalidCultureQueryFallsBackToAcceptLanguage()
    {
        var manifest = new FurionPluginManifest { Id = "demo-plugin", Name = "Demo", Version = "1.0.0" };
        var record = MakeRecord("demo-plugin", manifest, FurionPluginState.Enabled);
        var localizer = new StubManifestLocalizer();
        var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.Request.QueryString = new QueryString("?culture=../../etc/passwd");
        accessor.HttpContext.Request.Headers.AcceptLanguage = "zh-CN";
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [record] },
            localizer,
            accessor);

        _ = controller.List();

        await Assert.That(localizer.LastCulture).IsEqualTo("zh-CN");
    }

    /// <summary>
    /// 验证详情接口同样传递 <c>culture</c> 查询参数
    /// </summary>
    [Test]
    public async Task Detail_CultureQueryIsPassedToManifestLocalizer()
    {
        var manifest = new FurionPluginManifest { Id = "demo-plugin", Name = "Demo", Version = "1.0.0" };
        var record = MakeRecord("demo-plugin", manifest, FurionPluginState.Enabled);
        var localizer = new StubManifestLocalizer();
        var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.Request.QueryString = new QueryString("?culture=fr-FR");
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [record] },
            localizer,
            accessor);

        _ = controller.Detail("demo-plugin");

        await Assert.That(localizer.LastCulture).IsEqualTo("fr-FR");
    }

    /// <summary>
    /// 验证残留接口返回泄漏源、探针与可疑原因
    /// </summary>
    [Test]
    public async Task Residue_ReturnsLeaksProbesAndSuspectedCauses()
    {
        var report = new FurionPluginResidueReport(
            "demo",
            FurionPluginResidueStatus.LeakSuspected,
            DateTimeOffset.UnixEpoch,
            loadContextReclaimed: false,
            leaks: [new FurionPluginResidueLeak(FurionPluginResidueSources.StaticCaches, "Clear the cache.", 2, "Demo.Cache.s_entries (2)")],
            suspectedCauses: ["The load context stayed alive."],
            deepDiagnosisHint: "Run dotnet-dump.");
        var probes = new[]
        {
            new FurionPluginResidueProbeResult(FurionPluginResidueSources.StaticCaches, FurionPluginResidueProbeStatus.Leak),
            new FurionPluginResidueProbeResult(FurionPluginResidueSources.Endpoints, FurionPluginResidueProbeStatus.Failed)
        };
        typeof(FurionPluginResidueReport).GetProperty(nameof(FurionPluginResidueReport.Probes))!.GetSetMethod(nonPublic: true)!.Invoke(report, [probes]);
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [], ResidueReports = [report] },
            new StubManifestLocalizer(),
            new StubHttpContextAccessor());

        var result = controller.Residue();

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxResidueRow[]>())!;
        var row = (await Assert.That(body).HasSingleItem())!;
        await Assert.That(row.PluginId).IsEqualTo("demo");
        await Assert.That(row.CheckedAtUtc).IsEqualTo(report.CheckedAtUtc);
        var leak = (await Assert.That(row.Leaks).HasSingleItem())!;
        await Assert.That(leak.Source).IsEqualTo(FurionPluginResidueSources.StaticCaches);
        await Assert.That(leak.RetainedCount).IsEqualTo(2);
        await Assert.That(row.Probes.Select(probe => probe.Status)).IsEquivalentTo(new[] { "leak", "failed" });
        await Assert.That(row.SuspectedCauses).HasSingleItem();
        await Assert.That(row.DeepDiagnosisHint).IsEqualTo("Run dotnet-dump.");
    }

    /// <summary>
    /// 验证列表每个快照只读一次
    /// </summary>
    [Test]
    public async Task List_ReadsEachSnapshotOnce()
    {
        var administration = new StubPluginAdministration { RunningRecords = [] };
        var controller = new PluginsController(administration, new StubManifestLocalizer(), new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() });

        _ = controller.List();

        await Assert.That(administration.InstalledReads).IsEqualTo(1);
        await Assert.That(administration.RunningReads).IsEqualTo(1);
    }

    /// <summary>
    /// 验证宿主原生请求本地化优先于 <c>Accept-Language</c>
    /// </summary>
    [Test]
    public async Task List_PrefersNativeRequestCultureFeature()
    {
        var manifest = new FurionPluginManifest { Id = "demo-plugin", Name = "Demo", Version = "1.0.0" };
        var record = MakeRecord("demo-plugin", manifest, FurionPluginState.Enabled);
        var localizer = new StubManifestLocalizer();
        var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.Request.Headers.AcceptLanguage = "en-US";
        accessor.HttpContext.Features.Set<IRequestCultureFeature>(new StubRequestCultureFeature("zh-CN"));
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [record] },
            localizer,
            accessor);

        _ = controller.List();

        await Assert.That(localizer.LastCulture).IsEqualTo("zh-CN");
    }

    /// <summary>
    /// 验证列表包含已禁用插件且公开路径为空
    /// </summary>
    [Test]
    public async Task List_IncludesDisabledInstalledPlugins()
    {
        var manifest = new FurionPluginManifest { Id = "disabled-plugin", Name = "Disabled", Version = "1.0.0" };
        var disabled = MakeRecord("disabled-plugin", manifest, FurionPluginState.Disabled);
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [], InstalledRecords = [disabled] },
            new StubManifestLocalizer(),
            new StubHttpContextAccessor());

        var result = controller.List();

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginListResult>())!;
        var row = (await Assert.That(body.Items).HasSingleItem())!;
        await Assert.That(row.PluginId).IsEqualTo("disabled-plugin");
        await Assert.That(row.State).IsEqualTo("disabled");
        await Assert.That(row.PublicPath).IsNull();
    }

    /// <summary>
    /// 验证列表按安装或升级时间倒序并返回时间戳
    /// </summary>
    [Test]
    public async Task List_OrdersByInstalledAtDescending()
    {
        var older = MakeRecord("older", new FurionPluginManifest { Id = "older", Name = "Older", Version = "1.0.0" }, FurionPluginState.Enabled)
            with
        { InstalledAtUtc = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero) };
        var newer = MakeRecord("newer", new FurionPluginManifest { Id = "newer", Name = "Newer", Version = "1.0.0" }, FurionPluginState.Enabled)
            with
        { InstalledAtUtc = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero) };
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [older, newer] },
            new StubManifestLocalizer(),
            new StubHttpContextAccessor());

        var result = controller.List();

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginListResult>())!;
        await Assert.That(body.Items.Select(item => item.PluginId)).IsEquivalentTo(["newer", "older"]);
        await Assert.That(body.Items[0].InstalledAtUtc).IsEqualTo(newer.InstalledAtUtc);
    }

    /// <summary>
    /// 验证列表与详情采用清单声明的图标与主页
    /// </summary>
    [Test]
    public async Task ListAndDetail_ExposeIconAndHomepage()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "brand-plugin",
            Name = "Brand",
            Version = "1.0.0",
            Homepage = "https://example.com/brand",
            Icon = "assets/icon.svg",
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        var record = MakeRecord("brand-plugin", manifest, FurionPluginState.Enabled);
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [record], InstalledIds = ["brand-plugin"] },
            new StubManifestLocalizer(),
            new StubHttpContextAccessor());

        var list = (await Assert.That((await Assert.That(controller.List()).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginListResult>())!;
        var listRow = (await Assert.That(list.Items).HasSingleItem())!;
        await Assert.That(listRow.IconUrl).IsEqualTo("/furion/plugins/brand-plugin/icon");
        await Assert.That(listRow.PublicPath).IsEqualTo("/furion/brand-plugin");

        var detail = (await Assert.That((await Assert.That(controller.Detail("brand-plugin")).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginDetail>())!;
        await Assert.That(detail.About.IconUrl).IsEqualTo("/furion/plugins/brand-plugin/icon");
        await Assert.That(detail.About.Homepage).IsEqualTo("https://example.com/brand");
    }

    /// <summary>
    /// 验证详情返回信任状态、安装时间、解析后入口、管理面契约、端点说明与依赖者
    /// </summary>
    [Test]
    public async Task Detail_ExposesTrustInstallEntryContractsEndpointDescriptionAndDependents()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "detail-plugin",
            Name = "Detail",
            Version = "1.0.0",
            Entry = "manifest-entry.dll",
            Home = "/landing",
            AdministrationContracts = ["Furion.Plugins.Contracts.IDemoAdministration"],
            Endpoints =
            [
                new FurionPluginEndpoint
                {
                    Method = "GET",
                    Path = "/items",
                    Permission = "plugins.view",
                    Anonymous = false,
                    Description = "Localized endpoint",
                    Integrity = "hmac-sha256",
                    InteropOnly = true,
                    InteropCallers = ["caller-plugin"],
                    Realms = ["host", "self"]
                }
            ]
        };
        var record = MakeRecord("detail-plugin", manifest, FurionPluginState.Enabled) with
        {
            TrustStatus = FurionPackageTrustStatus.Trusted,
            Entry = "lib/net11.0/detail-plugin.dll"
        };
        var administration = new StubPluginAdministration
        {
            RunningRecords = [record],
            InstalledIds = ["detail-plugin"],
            Dependents = ["dependent-plugin"]
        };
        var controller = new PluginsController(administration, new StubManifestLocalizer(), new StubHttpContextAccessor());

        var detail = (await Assert.That((await Assert.That(controller.Detail("detail-plugin")).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginDetail>())!;
        var list = (await Assert.That((await Assert.That(controller.List()).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginListResult>())!;

        await Assert.That(detail.Identity.TrustStatus).IsEqualTo("trusted");
        await Assert.That(detail.Identity.InstalledAtUtc).IsEqualTo(record.InstalledAtUtc);
        await Assert.That(detail.Deployment.Entry).IsEqualTo("lib/net11.0/detail-plugin.dll");
        await Assert.That(detail.Deployment.Home).IsEqualTo("/landing");
        await Assert.That(detail.Deployment.AdministrationContracts).IsEquivalentTo(["Furion.Plugins.Contracts.IDemoAdministration"]);
        await Assert.That(detail.Endpoints[0].Description).IsEqualTo("Localized endpoint");
        await Assert.That(detail.Endpoints[0].Integrity).IsEqualTo("hmac-sha256");
        await Assert.That(detail.Endpoints[0].InteropOnly).IsTrue();
        await Assert.That(detail.Endpoints[0].InteropCallers).IsEquivalentTo(["caller-plugin"]);
        await Assert.That(detail.Endpoints[0].Realms).IsEquivalentTo(["host", "self"]);
        await Assert.That(detail.Dependents).IsEquivalentTo(["dependent-plugin"]);
        await Assert.That((await Assert.That(list.Items).HasSingleItem())!.Dependents).IsEquivalentTo(["dependent-plugin"]);
    }

    /// <summary>
    /// 验证批准作者时记录当前操作者并回显
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ApproveTrustedAuthor_PassesOperatorName(CancellationToken cancellationToken)
    {
        var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice")], "test"));
        var administration = new StubPluginAdministration { RunningRecords = [] };
        var controller = new PluginsController(administration, new StubManifestLocalizer(), accessor);

        var result = await controller.ApproveTrustedAuthor(new FurionSandboxApproveAuthorRequest(new string('A', 64), "label"), cancellationToken);

        var row = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxTrustedAuthorRow>())!;
        await Assert.That(row.ApprovedBy).IsEqualTo("alice");
        await Assert.That(administration.LastApprovedBy).IsEqualTo("alice");
    }

    /// <summary>
    /// 验证只有安装权限时批准不受信作者被拒绝
    /// </summary>
    /// <remarks>
    /// 批准作者是单独权限，安装权限不能顺带批准。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_ApproveWithoutTrustPermission_ReturnsForbidden(CancellationToken cancellationToken)
    {
        var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "alice"),
            new Claim(FurionDefaults.PermissionClaimType, "furion-sandbox.plugins.install")
        ], "test"));
        accessor.HttpContext.Request.Body = new MemoryStream(new byte[11]);
        var administration = new StubPluginAdministration { RunningRecords = [], DenyNextInstallWithTrust = true };
        var controller = new PluginsController(administration, new StubManifestLocalizer(), accessor, new FurionOptions { PluginHost = new FurionPluginHostOptions { MaxPackageSizeBytes = 1024 } }, identity: new StubPluginIdentity("furion-sandbox"));

        var result = await controller.Install(true, false, false, false, cancellationToken);

        await Assert.That((await Assert.That(result).IsTypeOf<StatusCodeResult>())!.StatusCode).IsEqualTo(StatusCodes.Status403Forbidden);
        await Assert.That(administration.LastApprovedBy).IsNull();
        await Assert.That(administration.TrustedAuthorEntries).IsEmpty();
    }

    /// <summary>
    /// 验证持有信任权限时批准作者并重试安装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_ApproveWithTrustPermission_ApprovesAndInstalls(CancellationToken cancellationToken)
    {
        var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "alice"),
            new Claim(FurionDefaults.PermissionClaimType, "furion-sandbox.plugins.trust")
        ], "test"));
        accessor.HttpContext.Request.Body = new MemoryStream(new byte[11]);
        var record = MakeRecord("demo-plugin", new FurionPluginManifest { Id = "demo-plugin", Name = "Demo", Version = "1.0.0" }, FurionPluginState.Enabled);
        var administration = new StubPluginAdministration
        {
            RunningRecords = [],
            DenyNextInstallWithTrust = true,
            InstallResult = [record]
        };
        var controller = new PluginsController(administration, new StubManifestLocalizer(), accessor, new FurionOptions { PluginHost = new FurionPluginHostOptions { MaxPackageSizeBytes = 1024 } }, identity: new StubPluginIdentity("furion-sandbox"));

        var result = await controller.Install(true, false, false, false, cancellationToken);

        await Assert.That(result).IsTypeOf<OkObjectResult>();
        await Assert.That(administration.LastApprovedBy).IsEqualTo("alice");
        await Assert.That(administration.TrustedAuthorEntries).HasSingleItem();
    }

    /// <summary>
    /// 验证两个上传动作只接受二进制包体
    /// </summary>
    [Test]
    public async Task PackageUploadActions_RequireBinaryContentTypes()
    {
        foreach (var name in new[] { nameof(PluginsController.Install), nameof(PluginsController.Upgrade) })
        {
            var method = typeof(PluginsController).GetMethod(name);
            await Assert.That(method).IsNotNull();
            var consumes = method.GetCustomAttributes(typeof(ConsumesAttribute), inherit: false).OfType<ConsumesAttribute>().FirstOrDefault();
            await Assert.That(consumes).IsNotNull();
            await Assert.That(consumes.ContentTypes).Contains("application/octet-stream");
            await Assert.That(consumes.ContentTypes).DoesNotContain("application/x-www-form-urlencoded");
            await Assert.That(consumes.ContentTypes).DoesNotContain("multipart/form-data");
        }
    }

    /// <summary>
    /// 验证上传包超过宿主配置上限时返回 413
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_PackageExceedsConfiguredLimit_Returns413(CancellationToken cancellationToken)
    {
        var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.Request.ContentLength = 11;
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [] },
            new StubManifestLocalizer(),
            accessor,
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    MaxPackageSizeBytes = 10
                }
            });

        var result = await controller.Install(false, false, false, false, cancellationToken);

        var content = (await Assert.That(result).IsTypeOf<ContentResult>())!;
        await Assert.That(content.StatusCode).IsEqualTo(StatusCodes.Status413PayloadTooLarge);
        await Assert.That(content.Content).Contains("10 bytes");
    }

    /// <summary>
    /// 验证分块上传超限返回 413 并放宽请求体上限
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_ChunkedBodyExceedsConfiguredLimit_Returns413(CancellationToken cancellationToken)
    {
        var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
        var requestSize = new StubMaxRequestBodySizeFeature();
        accessor.HttpContext.Features.Set<IHttpMaxRequestBodySizeFeature>(requestSize);
        accessor.HttpContext.Request.ContentLength = null;
        accessor.HttpContext.Request.Body = new MemoryStream(new byte[11]);
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [] },
            new StubManifestLocalizer(),
            accessor,
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    MaxPackageSizeBytes = 10
                }
            });

        var result = await controller.Install(false, false, false, false, cancellationToken);

        var content = (await Assert.That(result).IsTypeOf<ContentResult>())!;
        await Assert.That(content.StatusCode).IsEqualTo(StatusCodes.Status413PayloadTooLarge);
        await Assert.That(requestSize.MaxRequestBodySize).IsEqualTo(10);
    }

    /// <summary>
    /// 验证大脑配置缺失时上传上限为 0 并返回 413
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_MissingHostOptions_DoesNotFallBackToDefaultLimit(CancellationToken cancellationToken)
    {
        var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.Request.Body = new MemoryStream(new byte[11]);
        accessor.HttpContext.Request.ContentLength = 11;
        var controller = new PluginsController(new StubPluginAdministration { RunningRecords = [], InstalledRecords = [] }, new StubManifestLocalizer(), accessor);

        var result = await controller.Install(false, false, false, false, cancellationToken);

        var content = (await Assert.That(result).IsTypeOf<ContentResult>())!;
        await Assert.That(content.StatusCode).IsEqualTo(StatusCodes.Status413PayloadTooLarge);
        await Assert.That(content.Content).Contains("limit is 0 bytes");
    }

    /// <summary>
    /// 验证卸载请求的删除数据选项原样传给管理面
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_RemoveDataFalse_PassesOptionThatKeepsData(CancellationToken cancellationToken)
    {
        var manifest = new FurionPluginManifest { Id = "demo-plugin", Name = "Demo", Version = "1.0.0" };
        var record = MakeRecord("demo-plugin", manifest, FurionPluginState.Enabled);
        var administration = new StubPluginAdministration { RunningRecords = [record], UninstallRecords = [record] };
        var controller = new PluginsController(administration, new StubManifestLocalizer(), new StubHttpContextAccessor());

        _ = await controller.Uninstall("demo-plugin", confirmSystem: false, removeData: false, cancellationToken: cancellationToken);

        await Assert.That(administration.LastUninstallOptions).IsNotNull();
        await Assert.That(administration.LastUninstallOptions!.RemoveData).IsFalse();
        await Assert.That(administration.LastUninstallOptions.AllowSystem).IsFalse();
    }

    /// <summary>
    /// 验证卸载插件可级联处理依赖者
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_CascadeQuery_PassesCascadeOption(CancellationToken cancellationToken)
    {
        var manifest = new FurionPluginManifest { Id = "demo-plugin", Name = "Demo", Version = "1.0.0" };
        var record = MakeRecord("demo-plugin", manifest, FurionPluginState.Enabled);
        var administration = new StubPluginAdministration { RunningRecords = [record], UninstallRecords = [record] };
        var controller = new PluginsController(administration, new StubManifestLocalizer(), new StubHttpContextAccessor());

        _ = await controller.Uninstall("demo-plugin", confirmSystem: false, cascade: true, cancellationToken: cancellationToken);

        await Assert.That(administration.LastUninstallOptions).IsNotNull();
        await Assert.That(administration.LastUninstallOptions!.Cascade).IsTrue();
    }

    /// <summary>
    /// 验证卸载接口默认不删除插件数据
    /// </summary>
    [Test]
    public async Task Uninstall_DefaultRemoveDataQuery_KeepsData()
    {
        var parameter = typeof(PluginsController).GetMethod(nameof(PluginsController.Uninstall))!
            .GetParameters().Single(candidate => candidate.Name == "removeData");

        await Assert.That(parameter.HasDefaultValue).IsTrue();
        await Assert.That((bool)parameter.DefaultValue!).IsFalse()
            .Because("the uninstall endpoint must keep plugin data unless removeData=true is passed");
    }

    /// <summary>
    /// 验证卸载响应返回卸载中状态
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_ReturnsUninstallingState(CancellationToken cancellationToken)
    {
        var manifest = new FurionPluginManifest { Id = "demo-plugin", Name = "Demo", Version = "1.0.0" };
        var record = MakeRecord("demo-plugin", manifest, FurionPluginState.Enabled);
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [record], UninstallRecords = [record] },
            new StubManifestLocalizer(),
            new StubHttpContextAccessor());

        var result = await controller.Uninstall("demo-plugin", false, cancellationToken: cancellationToken);

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxOperationResult>())!;
        await Assert.That(body.State).IsEqualTo("uninstalling");
        await Assert.That((await Assert.That(body.Plugins).HasSingleItem())!).IsEqualTo("demo-plugin");
    }

    /// <summary>
    /// 验证重载返回插件标识
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Reload_ReturnsEnabledRecord(CancellationToken cancellationToken)
    {
        var manifest = new FurionPluginManifest { Id = "demo-plugin", Name = "Demo", Version = "1.0.0" };
        var record = MakeRecord("demo-plugin", manifest, FurionPluginState.Enabled);
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [record], ReloadRecords = [record] },
            new StubManifestLocalizer(),
            new StubHttpContextAccessor());

        var result = await controller.Reload("demo-plugin", false, cancellationToken);

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxOperationResult>())!;
        await Assert.That((await Assert.That(body.Plugins).HasSingleItem())!).IsEqualTo("demo-plugin");
    }

    /// <summary>
    /// 验证详情读取插件根目录文档，缺失时返回空
    /// </summary>
    /// <remarks>
    /// <c>readme.txt</c> 作为 <c>README.md</c> 的回退。
    /// 三类文档都缺失时文档为空。
    /// </remarks>
    [Test]
    public async Task Detail_IncludesRootDocuments_AndReportsMissingAsNull()
    {
        var root = Directory.CreateTempSubdirectory("furion-sandbox-docs-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(root, "README.md"), "# Demo");
            File.WriteAllText(Path.Combine(root, "LICENSE"), "MIT");
            File.WriteAllText(Path.Combine(root, "CHANGELOG.md"), "## 1.0.0");
            var manifest = new FurionPluginManifest { Id = "docs-plugin", Name = "Docs", Version = "1.0.0", Entry = "docs.dll" };
            var record = MakeRecord("docs-plugin", manifest, FurionPluginState.Enabled, installPath: root);
            var controller = new PluginsController(
                new StubPluginAdministration { RunningRecords = [record], InstalledIds = ["docs-plugin"] },
                new StubManifestLocalizer(),
                new StubHttpContextAccessor());

            var body = (await Assert.That((await Assert.That(controller.Detail("docs-plugin")).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginDetail>())!;

            await Assert.That(body.Documents).IsNotNull();
            await Assert.That(body.Documents.Readme).IsEqualTo("# Demo");
            await Assert.That(body.Documents.License).IsEqualTo("MIT");
            await Assert.That(body.Documents.Changelog).IsEqualTo("## 1.0.0");

            var fallbackRoot = Directory.CreateTempSubdirectory("furion-sandbox-docs-txt-").FullName;
            try
            {
                File.WriteAllText(Path.Combine(fallbackRoot, "readme.txt"), "Plain readme");
                var fallbackRecord = MakeRecord("txt-plugin", new FurionPluginManifest { Id = "txt-plugin", Name = "Txt", Version = "1.0.0", Entry = "docs.dll" }, FurionPluginState.Enabled, installPath: fallbackRoot);
                var fallbackController = new PluginsController(
                    new StubPluginAdministration { RunningRecords = [fallbackRecord], InstalledIds = ["txt-plugin"] },
                    new StubManifestLocalizer(),
                    new StubHttpContextAccessor());

                var fallback = (await Assert.That((await Assert.That(fallbackController.Detail("txt-plugin")).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginDetail>())!;

                await Assert.That(fallback.Documents).IsNotNull();
                await Assert.That(fallback.Documents.Readme).IsEqualTo("Plain readme");
                await Assert.That(fallback.Documents.License).IsNull();
            }
            finally
            {
                Directory.Delete(fallbackRoot, recursive: true);
            }

            var emptyRoot = Directory.CreateTempSubdirectory("furion-sandbox-docs-empty-").FullName;
            try
            {
                var emptyRecord = MakeRecord("empty-plugin", new FurionPluginManifest { Id = "empty-plugin", Name = "Empty", Version = "1.0.0", Entry = "docs.dll" }, FurionPluginState.Enabled, installPath: emptyRoot);
                var emptyController = new PluginsController(
                    new StubPluginAdministration { RunningRecords = [emptyRecord], InstalledIds = ["empty-plugin"] },
                    new StubManifestLocalizer(),
                    new StubHttpContextAccessor());

                var empty = (await Assert.That((await Assert.That(emptyController.Detail("empty-plugin")).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginDetail>())!;

                await Assert.That(empty.Documents).IsNull();
            }
            finally
            {
                Directory.Delete(emptyRoot, recursive: true);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// 验证已签名全字段清单映射为分组详情
    /// </summary>
    [Test]
    public async Task Detail_SignedFullManifest_MapsAllGroups()
    {
        var signedAt = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
        var manifest = new FurionPluginManifest
        {
            Id = "demo-plugin",
            Name = "Demo",
            Version = "1.2.3",
            Description = "A demo plugin",
            Author = "Alice",
            Company = "Acme",
            Contact = new FurionPluginContact { Email = "alice@example.com", Url = "https://example.com" },
            License = "MIT",
            Repository = "https://example.com/demo",
            TargetFurionVersion = "6",
            Entry = "demo-plugin.dll",
            IsSystem = true,
            Dependencies = [new FurionPluginDependency { Id = "furion-sqlite", MinimumVersion = FurionSemanticVersion.Parse("1.0.0"), MaximumVersion = FurionSemanticVersion.Parse("2.0.0") }],
            NuGetPackages = new Dictionary<string, string> { ["Newtonsoft.Json"] = "13.0.3" },
            Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/list", Permission = "read", Anonymous = false }],
            TargetFrameworks = ["net11.0"],
            SharedContracts = ["Demo.Contracts"],
            HostAssemblies = ["Acme.Common"],
            Signature = new FurionPluginSignature
            {
                Algorithm = "RSA-SHA256",
                Fingerprint = "AB:CD:EF",
                Signer = "Alice <alice@example.com>",
                SignedAtUtc = signedAt,
                PublicKey = "pk",
                Value = "value"
            },
            Licensing = new FurionPluginLicensing { Required = true }
        };
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [MakeRecord("demo-plugin", manifest, FurionPluginState.Enabled)], InstalledIds = ["demo-plugin"] },
            new StubManifestLocalizer(),
            new StubHttpContextAccessor());

        var result = controller.Detail("demo-plugin");

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginDetail>())!;
        await Assert.That(body.Identity.PluginId).IsEqualTo("demo-plugin");
        await Assert.That(body.Identity.Name).IsEqualTo("Demo");
        await Assert.That(body.Identity.Version).IsEqualTo("1.2.3");
        await Assert.That(body.Identity.State).IsEqualTo("enabled");
        await Assert.That(body.Identity.Source).IsEqualTo("installed");
        await Assert.That(body.Identity.Failure).IsNull();
        await Assert.That(body.About.Description).IsEqualTo("A demo plugin");
        await Assert.That(body.About.Author).IsEqualTo("Alice");
        await Assert.That(body.About.Company).IsEqualTo("Acme");
        await Assert.That(body.About.ContactEmail).IsEqualTo("alice@example.com");
        await Assert.That(body.About.ContactUrl).IsEqualTo("https://example.com");
        await Assert.That(body.About.License).IsEqualTo("MIT");
        await Assert.That(body.About.Repository).IsEqualTo("https://example.com/demo");
        await Assert.That(body.About.TargetFurionVersion).IsEqualTo("6");
        await Assert.That(body.Deployment.Shape).IsEqualTo("inProcess");
        await Assert.That(body.Deployment.Slot).IsEqualTo("plugin");
        await Assert.That(body.Deployment.Entry).IsEqualTo("demo-plugin.dll");
        await Assert.That(body.Deployment.System).IsTrue();
        await Assert.That(body.Deployment.HasFrontend).IsFalse();
        await Assert.That(body.Deployment.HasProcess).IsFalse();
        await Assert.That(body.Deployment.TargetFrameworks).HasSingleItem();
        await Assert.That(body.Deployment.TargetFrameworks[0]).IsEqualTo("net11.0");
        await Assert.That(body.Deployment.SharedContracts).HasSingleItem();
        await Assert.That(body.Deployment.HostAssemblies).HasSingleItem();
        await Assert.That(body.Deployment.HostAssemblies[0]).IsEqualTo("Acme.Common");
        var dependency = (await Assert.That(body.Dependencies).HasSingleItem())!;
        await Assert.That(dependency.Id).IsEqualTo("furion-sqlite");
        await Assert.That(dependency.Constraint).IsEqualTo(">=1.0.0 <2.0.0");
        await Assert.That(body.NuGetPackages).HasSingleItem();
        await Assert.That(body.NuGetPackages["Newtonsoft.Json"]).IsEqualTo("13.0.3");
        var endpoint = (await Assert.That(body.Endpoints).HasSingleItem())!;
        await Assert.That(endpoint.Method).IsEqualTo("GET");
        await Assert.That(endpoint.Path).IsEqualTo("/list");
        await Assert.That(endpoint.Permission).IsEqualTo("read");
        await Assert.That(endpoint.Anonymous).IsFalse();
        await Assert.That(body.Signature.Signed).IsTrue();
        await Assert.That(body.Signature.Signer).IsEqualTo("Alice <alice@example.com>");
        await Assert.That(body.Signature.Fingerprint).IsEqualTo("AB:CD:EF");
        await Assert.That(body.Signature.SignedAt).IsEqualTo(signedAt);
        await Assert.That(body.Licensing).IsNotNull();
        await Assert.That(body.Licensing!.Required).IsTrue();
    }

    /// <summary>
    /// 验证未签名空清单返回稳定空集合与空值
    /// </summary>
    [Test]
    public async Task Detail_UnsignedEmptyManifest_StableEmpties()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "loose-plugin",
            Name = "Loose",
            Version = "0.1.0"
        };
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [MakeRecord("loose-plugin", manifest, FurionPluginState.Failed, "boom")], InstalledIds = ["loose-plugin"] },
            new StubManifestLocalizer(),
            new StubHttpContextAccessor());

        var result = controller.Detail("loose-plugin");

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginDetail>())!;
        await Assert.That(body.Identity.State).IsEqualTo("failed");
        await Assert.That(body.Identity.Failure).IsEqualTo("boom");
        await Assert.That(body.About.Description).IsNull();
        await Assert.That(body.About.Author).IsNull();
        await Assert.That(body.About.ContactEmail).IsNull();
        await Assert.That(body.Deployment.Shape).IsEqualTo("inProcess");
        await Assert.That(body.Deployment.System).IsFalse();
        await Assert.That(body.Deployment.TargetFrameworks).IsEmpty();
        await Assert.That(body.Deployment.SharedContracts).IsEmpty();
        await Assert.That(body.Deployment.HostAssemblies).IsEmpty();
        await Assert.That(body.Dependencies).IsEmpty();
        await Assert.That(body.NuGetPackages).IsEmpty();
        await Assert.That(body.Endpoints).IsEmpty();
        await Assert.That(body.Signature.Signed).IsFalse();
        await Assert.That(body.Signature.Signer).IsNull();
        await Assert.That(body.Signature.Fingerprint).IsNull();
        await Assert.That(body.Signature.SignedAt).IsNull();
        await Assert.That(body.Licensing).IsNull();
    }

    /// <summary>
    /// 验证进程形状插件置进程标记且入口为空
    /// </summary>
    [Test]
    public async Task Detail_ProcessShape_ReportsProcessFlags()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "sidecar",
            Name = "Sidecar",
            Version = "1.0.0",
            Shape = FurionPluginShape.Process,
            Process = new FurionPluginProcess()
        };
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [MakeRecord("sidecar", manifest, FurionPluginState.Enabled)], InstalledIds = ["sidecar"] },
            new StubManifestLocalizer(),
            new StubHttpContextAccessor());

        var result = controller.Detail("sidecar");

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginDetail>())!;
        await Assert.That(body.Deployment.Shape).IsEqualTo("process");
        await Assert.That(body.Deployment.HasProcess).IsTrue();
        await Assert.That(body.Deployment.HasFrontend).IsFalse();
        await Assert.That(body.Deployment.Entry).IsNull();
    }

    /// <summary>
    /// 验证开发模式直载的来源标识为 <c>developer</c>
    /// </summary>
    [Test]
    public async Task Detail_DeveloperRecord_SourceIsDeveloper()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "dev-plugin",
            Name = "Dev",
            Version = "0.0.1"
        };
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [MakeRecord("dev-plugin", manifest, FurionPluginState.Enabled)], InstalledIds = [] },
            new StubManifestLocalizer(),
            new StubHttpContextAccessor());

        var result = controller.Detail("dev-plugin");

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginDetail>())!;
        await Assert.That(body.Identity.Source).IsEqualTo("developer");
    }

    /// <summary>
    /// 验证运行面未知标识返回 404
    /// </summary>
    [Test]
    public async Task Detail_UnknownId_Returns404()
    {
        var controller = new PluginsController(new StubPluginAdministration { RunningRecords = [], InstalledIds = [] }, new StubManifestLocalizer(),
            new StubHttpContextAccessor());

        var result = controller.Detail("missing");

        await Assert.That(result).IsTypeOf<NotFoundResult>();
    }

    /// <summary>
    /// 构造插件记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="manifest">插件清单</param>
    /// <param name="state">运行状态</param>
    /// <param name="failure">失败摘要，默认空</param>
    /// <param name="installPath">安装目录，默认空，为空时用固定测试路径</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord MakeRecord(string pluginId, FurionPluginManifest manifest, FurionPluginState state, string? failure = null, string? installPath = null) => new()
    {
        PluginId = pluginId,
        Manifest = manifest,
        State = state,
        InstallPath = installPath ?? "/opt/plugins/" + pluginId,
        InstalledAtUtc = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
        Failure = failure
    };
}

/// <summary>
/// 测试用插件管理面桩
/// </summary>
internal sealed class StubPluginAdministration : IFurionPluginAdministration
{
    /// <inheritdoc />
    public Task InitializeAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <summary>
    /// 运行面记录
    /// </summary>
    public required List<FurionPluginRecord> RunningRecords { get; init; } = [];

    /// <summary>
    /// 运行面快照被读取的次数
    /// </summary>
    public int RunningReads { get; private set; }

    /// <inheritdoc />
    public IReadOnlyList<FurionPluginRecord> Running
    {
        get
        {
            RunningReads++;
            return RunningRecords;
        }
    }

    /// <summary>
    /// 安装账本里的插件标识
    /// </summary>
    public List<string> InstalledIds { get; init; } = [];

    /// <summary>
    /// 已安装记录，为空时从运行记录按安装账本过滤
    /// </summary>
    public List<FurionPluginRecord> InstalledRecords { get; init; } = [];

    /// <summary>
    /// 安装账本快照被读取的次数
    /// </summary>
    public int InstalledReads { get; private set; }

    /// <inheritdoc />
    public IReadOnlyList<FurionPluginRecord> Installed
    {
        get
        {
            InstalledReads++;
            return InstalledRecords.Count > 0
                ? InstalledRecords
                : RunningRecords
                    .Where(record => InstalledIds.Contains(record.PluginId, StringComparer.Ordinal))
                    .ToArray();
        }
    }

    /// <inheritdoc />
    public bool IsInstalled(string pluginId) => InstalledIds.Contains(pluginId, StringComparer.Ordinal);

    /// <inheritdoc />
    public bool IsActive(string pluginId) => true;

    /// <inheritdoc />
    public FurionPluginRecord? Find(string pluginId) =>
        RunningRecords.FirstOrDefault(record => string.Equals(record.PluginId, pluginId, StringComparison.Ordinal));

    /// <inheritdoc />
    public string GetPublicPrefix(string pluginId)
    {
        _ = Find(pluginId)?.Manifest ?? throw new FurionPluginNotFoundException(pluginId);
        return "/furion/" + pluginId;
    }

    /// <inheritdoc />
    public string GetFrontendPrefix(string pluginId)
    {
        var manifest = Find(pluginId)?.Manifest ?? throw new FurionPluginNotFoundException(pluginId);
        var basePath = manifest.Frontend?.BasePath?.Trim('/');
        return string.IsNullOrEmpty(basePath)
            ? "/furion/" + pluginId
            : "/furion/" + pluginId + "/" + basePath;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> FindDependents(string pluginId) => Dependents;

    /// <summary>
    /// 依赖本插件的插件标识
    /// </summary>
    public List<string> Dependents { get; init; } = [];

    /// <inheritdoc />
    public IReadOnlyList<FurionPendingRestartInformation> PendingRestarts => [];

    /// <inheritdoc />
    public IReadOnlyList<string> PendingCleanup => [];

    /// <summary>
    /// 卸载返回的记录
    /// </summary>
    public List<FurionPluginRecord> UninstallRecords { get; init; } = [];

    /// <summary>
    /// 重载返回的记录
    /// </summary>
    public List<FurionPluginRecord> ReloadRecords { get; init; } = [];

    /// <summary>
    /// 下一次安装是否模拟不受信作者拒绝
    /// </summary>
    public bool DenyNextInstallWithTrust { get; set; }

    /// <summary>
    /// 模拟安装成功返回的插件记录
    /// </summary>
    public IReadOnlyList<FurionPluginRecord>? InstallResult { get; set; }

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionPluginRecord>> InstallAsync(Stream package, FurionInstallOptions? options, CancellationToken cancellationToken)
    {
        if (DenyNextInstallWithTrust)
        {
            DenyNextInstallWithTrust = false;
            throw FurionPluginOperationException.TrustUntrusted("demo-plugin", new string('A', 64), "signer");
        }

        if (InstallResult is not null)
        {
            return Task.FromResult(InstallResult);
        }

        throw new NotSupportedException();
    }

    /// <summary>
    /// 最近一次卸载请求的选项
    /// </summary>
    public FurionUninstallOptions? LastUninstallOptions { get; private set; }

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionPluginRecord>> UninstallAsync(string pluginId, FurionUninstallOptions? options = null, CancellationToken cancellationToken = default)
    {
        LastUninstallOptions = options;
        return Task.FromResult<IReadOnlyList<FurionPluginRecord>>(UninstallRecords);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionPluginRecord>> EnableAsync(string pluginId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FurionPluginRecord>>(RunningRecords);

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionPluginRecord>> DisableAsync(string pluginId, FurionDisableOptions? options = null, CancellationToken cancellationToken = default)
    {
        LastDisableOptions = options;
        return Task.FromResult<IReadOnlyList<FurionPluginRecord>>(RunningRecords);
    }

    /// <summary>
    /// 最近一次禁用选项
    /// </summary>
    public FurionDisableOptions? LastDisableOptions { get; private set; }

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionPluginRecord>> ReloadAsync(string pluginId, FurionReloadOptions? options, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<FurionPluginRecord>>(ReloadRecords);

    /// <summary>
    /// 受信作者条目
    /// </summary>
    public List<FurionAuthorTrustEntry> TrustedAuthorEntries { get; } = [];

    /// <summary>
    /// 最近一次批准的操作者
    /// </summary>
    public string? LastApprovedBy { get; private set; }

    /// <inheritdoc />
    public IReadOnlyList<FurionAuthorTrustEntry> TrustedAuthors => TrustedAuthorEntries;

    /// <inheritdoc />
    public Task ApproveAuthorAsync(string fingerprint, string? label = null, string? approvedBy = null, CancellationToken cancellationToken = default)
    {
        LastApprovedBy = approvedBy;
        TrustedAuthorEntries.Add(new FurionAuthorTrustEntry(fingerprint, label, DateTimeOffset.UnixEpoch, FurionAuthorTrustEntry.AdminSource)
        {
            ApprovedBy = approvedBy
        });
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task RevokeAuthorAsync(string fingerprint, CancellationToken cancellationToken = default)
    {
        TrustedAuthorEntries.RemoveAll(entry => string.Equals(entry.Fingerprint, fingerprint, StringComparison.OrdinalIgnoreCase));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<FurionPluginHealthReport?> GetHealthAsync(string pluginId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionPluginHealthReport>> CheckHealthAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

    /// <summary>
    /// 残留报告
    /// </summary>
    public IReadOnlyList<FurionPluginResidueReport> ResidueReports { get; init; } = [];

    /// <inheritdoc />
    public IReadOnlyList<FurionPluginResidueReport> UnloadResidues => ResidueReports;

    /// <inheritdoc />
    public Task<FurionPluginResidueReport?> GetUnloadResidueAsync(string pluginId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    /// <summary>
    /// 后台清理的死信
    /// </summary>
    public List<FurionPluginCleanupDeadLetter> AbandonedCleanupRecords { get; init; } = [];

    /// <inheritdoc />
    IReadOnlyList<FurionPluginCleanupDeadLetter> IFurionPluginQuery.AbandonedCleanups => AbandonedCleanupRecords;

    /// <inheritdoc />
    Task<IReadOnlyList<FurionPluginRecord>> IFurionPluginLifecycleOperations.UpgradeAsync(Stream package, FurionInstallOptions? options, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support upgrades.");

    /// <inheritdoc />
    Task IFurionPluginLifecycleOperations.ProvisionLicenseAsync(string pluginId, string licenseDocument, CancellationToken cancellationToken) => throw new NotSupportedException("The test registry does not support license provisioning.");
}

/// <summary>
/// 测试用管理控制台插件身份
/// </summary>
/// <param name="pluginId">插件标识</param>
internal sealed class StubPluginIdentity(string pluginId) : IFurionPluginIdentity
{
    /// <inheritdoc />
    public string PluginId => pluginId;

    /// <inheritdoc />
    public FurionPluginMountSlot Mount => FurionPluginMountSlot.Admin;

    /// <inheritdoc />
    public string? BasePath => null;

    /// <inheritdoc />
    public string PublicPrefix => "/furion";

    /// <inheritdoc />
    public bool IsInstalled => true;

    /// <inheritdoc />
    public FurionPluginManifest? Manifest => null;
}

/// <summary>
/// 测试用 HTTP 上下文访问器桩
/// </summary>
internal sealed class StubHttpContextAccessor : IHttpContextAccessor
{
    /// <inheritdoc />
    public HttpContext? HttpContext { get; set; }
}

/// <summary>
/// 测试用请求体上限特性桩
/// </summary>
internal sealed class StubMaxRequestBodySizeFeature : IHttpMaxRequestBodySizeFeature
{
    /// <inheritdoc />
    public bool IsReadOnly => false;

    /// <inheritdoc />
    public long? MaxRequestBodySize { get; set; }
}

/// <summary>
/// 测试用清单本地化桩
/// </summary>
internal sealed class StubManifestLocalizer : IFurionManifestLocalizer
{
    /// <summary>
    /// 最近一次解析使用的语言
    /// </summary>
    public string? LastCulture { get; private set; }

    /// <summary>
    /// 可用的多语言覆盖清单文化名
    /// </summary>
    public IReadOnlyList<string> AvailableCultures { get; init; } = [];

    /// <inheritdoc />
    public IReadOnlyList<string> GetAvailableCultures(string installPath) => AvailableCultures;

    /// <inheritdoc />
    public FurionPluginManifest Resolve(string installPath, FurionPluginManifest baseManifest, string? culture)
    {
        LastCulture = culture;
        return baseManifest;
    }
}

/// <summary>
/// 测试用请求本地化特性
/// </summary>
/// <param name="culture">区域名</param>
internal sealed class StubRequestCultureFeature(string culture) : IRequestCultureFeature
{
    /// <inheritdoc />
    public RequestCulture RequestCulture { get; } = new(culture);

    /// <inheritdoc />
    public IRequestCultureProvider? Provider => null;
}
