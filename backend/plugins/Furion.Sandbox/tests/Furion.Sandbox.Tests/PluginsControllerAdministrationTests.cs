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
/// 每个变更动作使用独立权限短码，调用时把操作者写进管理审计日志。
/// </remarks>
public sealed class PluginsControllerAdministrationTests
{
    /// <summary>
    /// 验证每个变更动作使用独立权限短码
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

        _ = await controller.Uninstall("demo-plugin", confirmSystem: false, cancellationToken);

        await Assert.That(logger.Messages).Contains(message => message.Contains("uninstall", StringComparison.Ordinal)
            && message.Contains("demo-plugin", StringComparison.Ordinal)
            && message.Contains("alice", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证每个生命周期变更动作都把操作者写入管理审计日志
    /// </summary>
    /// <remarks>
    /// 审计日志是停用/重载/卸载唯一可追溯记录，漏一条就少一次问责线索。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LifecycleActions_WriteOperatorToAuditLog(CancellationToken cancellationToken)
    {
        var actions = new Dictionary<string, Func<PluginsController, Task>>(StringComparer.Ordinal)
        {
            ["enable"] = controller => controller.Enable("demo-plugin", cancellationToken),
            ["disable"] = controller => controller.Disable("demo-plugin", confirmSystem: false, cancellationToken),
            ["reload"] = controller => controller.Reload("demo-plugin", confirmSystem: false, cancellationToken),
            ["uninstall"] = controller => controller.Uninstall("demo-plugin", confirmSystem: false, cancellationToken)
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
    /// 图标路径不得跳出插件前端前缀
    /// </summary>
    [Test]
    public async Task CombineIconUrl_RejectsEscapingPaths()
    {
        await Assert.That(PluginsController.CombineIconUrl("/furion/demo/", "icon.png")).IsEqualTo("/furion/demo/icon.png");
        await Assert.That(PluginsController.CombineIconUrl("/furion/demo", "../icon.png")).IsNull();
        await Assert.That(PluginsController.CombineIconUrl("/furion/demo", "app/../../icon.png")).IsNull();
        await Assert.That(PluginsController.CombineIconUrl("/furion/demo", @"\\host\icon.png")).IsNull();
    }

    /// <summary>
    /// 受信作者指纹必须为 64 位十六进制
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
    /// 未签名放行必须同时持有受信作者权限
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
    /// 保留身份强制放行必须同时持有受信作者权限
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
    /// 替换系统插件必须同时持有受信作者权限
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
    /// 清理死信按插件标识排序返回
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
    /// 没有清理死信时返回空数组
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
    /// 清理死信端点继承类级 plugins.view 权限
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
    /// 固定插件身份的替身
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
