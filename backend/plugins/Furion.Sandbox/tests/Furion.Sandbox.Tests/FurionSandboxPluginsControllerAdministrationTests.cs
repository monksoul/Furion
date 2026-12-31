// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Scope;
using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Security.Claims;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 插件管理端点的权限粒度与操作者审计测试
/// </summary>
/// <remarks>
/// 每个变更动作声明细粒度权限短码，调用时把操作者写进管理审计日志。
/// </remarks>
public sealed class FurionSandboxPluginsControllerAdministrationTests
{
    /// <summary>
    /// 验证每个变更动作声明细粒度权限短码
    /// </summary>
    [Test]
    public async Task MutatingActions_UseGranularPermissions()
    {
        var expected = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [nameof(PluginsController.Install)] = "plugins.install",
            [nameof(PluginsController.Upgrade)] = "plugins.upgrade",
            [nameof(PluginsController.Enable)] = "plugins.enable",
            [nameof(PluginsController.Disable)] = "plugins.disable",
            [nameof(PluginsController.Reload)] = "plugins.reload",
            [nameof(PluginsController.Uninstall)] = "plugins.uninstall",
            [nameof(PluginsController.ApproveTrustedAuthor)] = "plugins.trust",
            [nameof(PluginsController.RevokeTrustedAuthor)] = "plugins.trust"
        };

        foreach (var (action, permission) in expected)
        {
            var method = typeof(PluginsController).GetMethod(action);
            var attribute = (await Assert.That((await Assert.That(method!.GetCustomAttributes(typeof(FurionPermissionAttribute), inherit: true)).HasSingleItem())!).IsTypeOf<FurionPermissionAttribute>())!;
            await Assert.That(attribute.Permission).IsEqualTo(permission);
        }
    }

    /// <summary>
    /// 验证卸载动作把操作者写入管理审计日志
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_WritesOperatorToAuditLog(CancellationToken cancellationToken)
    {
        var logger = new RecordingLogger();
        var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice")], "test"));
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [] },
            new StubManifestLocalizer(),
            accessor,
            loggerFactory: new RecordingLoggerFactory(logger));

        _ = await controller.Uninstall("demo-plugin", confirmSystem: false, cancellationToken: cancellationToken);

        await Assert.That(logger.Messages).Contains(message => message.Contains("uninstall", StringComparison.Ordinal)
            && message.Contains("demo-plugin", StringComparison.Ordinal)
            && message.Contains("alice", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证每个生命周期动作把操作者写入管理审计日志
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LifecycleActions_WriteOperatorToAuditLog(CancellationToken cancellationToken)
    {
        var actions = new Dictionary<string, Func<PluginsController, Task>>(StringComparer.Ordinal)
        {
            ["enable"] = controller => controller.Enable("demo-plugin", cancellationToken),
            ["disable"] = controller => controller.Disable("demo-plugin", confirmSystem: false, cancellationToken: cancellationToken),
            ["reload"] = controller => controller.Reload("demo-plugin", confirmSystem: false, cancellationToken),
            ["uninstall"] = controller => controller.Uninstall("demo-plugin", confirmSystem: false, cancellationToken: cancellationToken)
        };

        foreach (var (action, invoke) in actions)
        {
            var logger = new RecordingLogger();
            var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
            accessor.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice")], "test"));
            var controller = new PluginsController(
                new StubPluginAdministration { RunningRecords = [] },
                new StubManifestLocalizer(),
                accessor,
                loggerFactory: new RecordingLoggerFactory(logger));

            await invoke(controller);

            await Assert.That(logger.Messages).Contains(message => message.Contains(action, StringComparison.Ordinal)
                && message.Contains("demo-plugin", StringComparison.Ordinal)
                && message.Contains("alice", StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// 验证卸载日志净化插件标识里的控制字符
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_ControlCharactersInPluginId_AreSanitizedInAuditLog(CancellationToken cancellationToken)
    {
        var logger = new RecordingLogger();
        var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "alice")], "test"));
        var controller = new PluginsController(
            new StubPluginAdministration { RunningRecords = [] },
            new StubManifestLocalizer(),
            accessor,
            loggerFactory: new RecordingLoggerFactory(logger));

        _ = await controller.Uninstall("bad\nplugin", confirmSystem: false, cancellationToken: cancellationToken);

        await Assert.That(logger.Messages.Any(message => message.Contains("badplugin", StringComparison.Ordinal))).IsTrue();
        await Assert.That(logger.Messages.Any(static message => message.Contains('\n') || message.Contains('\r'))).IsFalse()
            .Because("client-controlled identifiers must not forge audit log lines.");
    }

    /// <summary>
    /// 验证图标路径不得跳出插件安装目录
    /// </summary>
    [Test]
    public async Task TryResolveIconFile_RejectsEscapingPaths()
    {
        var root = Directory.CreateTempSubdirectory("furion-icon-").FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "icon.png"), "x");

            await Assert.That(PluginsController.TryResolveIconFile(root, "icon.png", out var path, out var contentType)).IsTrue();
            await Assert.That(path).IsEqualTo(Path.Combine(root, "icon.png"));
            await Assert.That(contentType).IsEqualTo("image/png");

            await Assert.That(PluginsController.TryResolveIconFile(root, "../icon.png", out _, out _)).IsFalse();
            await Assert.That(PluginsController.TryResolveIconFile(root, "app/../../icon.png", out _, out _)).IsFalse();
            await Assert.That(PluginsController.TryResolveIconFile(root, @"\\host\icon.png", out _, out _)).IsFalse();
            await Assert.That(PluginsController.TryResolveIconFile(root, "missing.png", out _, out _)).IsFalse();
            await Assert.That(PluginsController.TryResolveIconFile(root, "icon.txt", out _, out _)).IsFalse();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// 验证受信作者指纹必须为 64 字符十六进制
    /// </summary>
    [Test]
    public async Task ApproveTrustedAuthor_InvalidFingerprint_FailsValidation()
    {
        var invalid = ValidateWithMvc(new FurionSandboxApproveAuthorRequest("not-a-fingerprint", null));
        await Assert.That(invalid.ErrorCount).IsGreaterThan(0);
        await Assert.That(invalid.Keys.Any(static key => key.Contains(nameof(FurionSandboxApproveAuthorRequest.Fingerprint), StringComparison.Ordinal))).IsTrue();

        var missing = ValidateWithMvc(new FurionSandboxApproveAuthorRequest(null!, null));
        await Assert.That(missing.ErrorCount).IsGreaterThan(0);
    }

    /// <summary>
    /// 验证受信作者标签最长 64 字符
    /// </summary>
    [Test]
    public async Task ApproveTrustedAuthor_OversizedLabel_FailsValidation()
    {
        var oversized = new string('x', 65);
        var invalid = ValidateWithMvc(new FurionSandboxApproveAuthorRequest(new string('A', 64), oversized));
        await Assert.That(invalid.ErrorCount).IsGreaterThan(0);
        await Assert.That(invalid.Keys.Any(static key => key.Contains(nameof(FurionSandboxApproveAuthorRequest.Label), StringComparison.Ordinal))).IsTrue();

        var valid = ValidateWithMvc(new FurionSandboxApproveAuthorRequest(new string('A', 64), new string('x', 64)));
        await Assert.That(valid.ErrorCount).IsEqualTo(0);
    }

    /// <summary>
    /// 验证撤销受信作者时非法指纹返回 400
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RevokeTrustedAuthor_InvalidFingerprint_Returns400(CancellationToken cancellationToken)
    {
        var controller = CreateController("furion-sandbox.plugins.trust");

        var result = await controller.RevokeTrustedAuthor("not-a-fingerprint", cancellationToken);

        var badRequest = (await Assert.That(result).IsTypeOf<BadRequestObjectResult>())!;
        await Assert.That(badRequest.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest)
            .Because("an invalid fingerprint must be a validation error, not an unhandled exception.");
    }

    /// <summary>
    /// 验证持有总管理权限时允许未签名安装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_AllowUnsigned_TopLevelManagePermission_IsAllowed(CancellationToken cancellationToken)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FurionDefaults.PermissionClaimType, "furion-sandbox.manage")],
            "test"));
        var installer = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FurionDefaults.PermissionClaimType, "furion-sandbox.plugins.install")],
            "test"));

        await Assert.That(PluginsController.HasTrustPermission(user, "furion-sandbox")).IsTrue()
            .Because("the top-level plugins.manage permission must grant every plugin-management permission below it, including untrusted-author approval.");
        await Assert.That(PluginsController.HasTrustPermission(installer, "furion-sandbox")).IsFalse()
            .Because("an install permission must not be treated as trust or manage.");
    }

    /// <summary>
    /// 验证未签名放行必须同时持有受信作者权限
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_AllowUnsigned_RequiresTrustPermission(CancellationToken cancellationToken)
    {
        var controller = CreateController("furion-sandbox.plugins.install");

        var result = await controller.Install(approve: false, allowUnsigned: true, overrideReservedIdentity: false, confirmSystem: false, cancellationToken);

        var status = (await Assert.That(result).IsTypeOf<StatusCodeResult>())!;
        await Assert.That(status.StatusCode).IsEqualTo(StatusCodes.Status403Forbidden);
    }

    /// <summary>
    /// 验证保留身份强制放行必须同时持有受信作者权限
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Upgrade_OverrideReservedIdentity_RequiresTrustPermission(CancellationToken cancellationToken)
    {
        var controller = CreateController("furion-sandbox.plugins.upgrade");

        var result = await controller.Upgrade(allowDowngrade: false, allowUnsigned: false, approve: false, overrideReservedIdentity: true, confirmSystem: false, cancellationToken);

        var status = (await Assert.That(result).IsTypeOf<StatusCodeResult>())!;
        await Assert.That(status.StatusCode).IsEqualTo(StatusCodes.Status403Forbidden);
    }

    /// <summary>
    /// 验证替换系统插件必须同时持有受信作者权限
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_ConfirmSystem_RequiresTrustPermission(CancellationToken cancellationToken)
    {
        var controller = CreateController("furion-sandbox.plugins.install");

        var result = await controller.Install(approve: false, allowUnsigned: false, overrideReservedIdentity: false, confirmSystem: true, cancellationToken);

        var status = (await Assert.That(result).IsTypeOf<StatusCodeResult>())!;
        await Assert.That(status.StatusCode).IsEqualTo(StatusCodes.Status403Forbidden);
    }

    /// <summary>
    /// 验证清理死信按插件标识排序返回
    /// </summary>
    [Test]
    public async Task CleanupDeadLetters_ReturnsRowsSortedByPluginId()
    {
        var administration = new StubPluginAdministration
        {
            RunningRecords = [],
            AbandonedCleanupRecords =
            [
                new FurionPluginCleanupDeadLetter("zeta", 3),
                new FurionPluginCleanupDeadLetter("alpha", 2)
            ]
        };
        var controller = new PluginsController(administration, new StubManifestLocalizer(), new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() });

        var result = controller.CleanupDeadLetters();

        var rows = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxCleanupDeadLetterRow[]>())!;
        await Assert.That(rows.Length).IsEqualTo(2);
        await Assert.That(rows[0].PluginId).IsEqualTo("alpha");
        await Assert.That(rows[0].Attempts).IsEqualTo(2);
        await Assert.That(rows[1].PluginId).IsEqualTo("zeta");
        await Assert.That(rows[1].Attempts).IsEqualTo(3);
    }

    /// <summary>
    /// 验证没有清理死信时返回空数组
    /// </summary>
    [Test]
    public async Task CleanupDeadLetters_Empty_ReturnsEmptyArray()
    {
        var administration = new StubPluginAdministration { RunningRecords = [] };
        var controller = new PluginsController(administration, new StubManifestLocalizer(), new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() });

        var result = controller.CleanupDeadLetters();

        var rows = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxCleanupDeadLetterRow[]>())!;
        await Assert.That(rows).IsEmpty();
    }

    /// <summary>
    /// 验证清理死信端点继承类级 <c>plugins.view</c> 权限
    /// </summary>
    [Test]
    public async Task CleanupDeadLetters_InheritsClassLevelViewPermission()
    {
        var method = typeof(PluginsController).GetMethod(nameof(PluginsController.CleanupDeadLetters));
        await Assert.That(method!.GetCustomAttributes(typeof(FurionPermissionAttribute), inherit: true)).IsEmpty();

        var controllerAttribute = (FurionPermissionAttribute)typeof(PluginsController)
            .GetCustomAttributes(typeof(FurionPermissionAttribute), inherit: true)
            .Single();
        await Assert.That(controllerAttribute.Permission).IsEqualTo(FurionSandboxPermissions.ViewPlugins);
    }

    /// <summary>
    /// 构造 MVC 模型校验器并校验模型
    /// </summary>
    /// <param name="model">请求模型</param>
    /// <returns>校验后的模型状态</returns>
    private static ModelStateDictionary ValidateWithMvc(object model)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMvcCore().AddDataAnnotations();
        using var provider = services.BuildServiceProvider();
        var actionContext = new ActionContext(
            new DefaultHttpContext { RequestServices = provider },
            new RouteData(),
            new ActionDescriptor());

        provider.GetRequiredService<IObjectModelValidator>()
            .Validate(actionContext, validationState: null, prefix: string.Empty, model: model);

        return actionContext.ModelState;
    }

    /// <summary>
    /// 用给定权限码构造控制器
    /// </summary>
    /// <param name="permission">当前用户持有的完整权限码</param>
    /// <returns>插件管理控制器</returns>
    private static PluginsController CreateController(string permission)
    {
        var accessor = new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(FurionDefaults.PermissionClaimType, permission)],
            "test"));
        return new PluginsController(
            new StubPluginAdministration { RunningRecords = [] },
            new StubManifestLocalizer(),
            accessor,
            identity: new StubIdentity());
    }

    /// <summary>
    /// 固定插件身份的桩
    /// </summary>
    private sealed class StubIdentity : IFurionPluginIdentity
    {
        /// <inheritdoc />
        public string PluginId => "furion-sandbox";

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
    /// 记录消息的日志器
    /// </summary>
    private sealed class RecordingLogger : ILogger
    {
        /// <summary>
        /// 已记录消息
        /// </summary>
        public List<string> Messages { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Add(formatter(state, exception));
    }

    /// <summary>
    /// 返回固定日志器的工厂
    /// </summary>
    /// <param name="logger">日志器</param>
    private sealed class RecordingLoggerFactory(ILogger logger) : ILoggerFactory
    {
        /// <inheritdoc />
        public void AddProvider(ILoggerProvider provider)
        {
        }

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => logger;

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}
