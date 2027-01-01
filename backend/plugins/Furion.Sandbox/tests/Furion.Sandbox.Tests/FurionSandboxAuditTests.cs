// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Furion.Sandbox.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Claims;
using System.Security.Principal;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 管理操作审计测试
/// </summary>
/// <remarks>
/// 管理写操作成功、拒绝与失败都落盘。
/// 审计只记非 GET 请求。
/// </remarks>
public sealed class FurionSandboxAuditTests
{
    /// <summary>
    /// 验证审计文件不可写时记录失败返回假并写日志
    /// </summary>
    [Test]
    public async Task AuditStore_UnwritablePath_SurfacesFailure()
    {
        var directory = CreateTempDirectory();
        try
        {
            _ = Directory.CreateDirectory(Path.Combine(directory, FurionSandboxAuditStore.FileName));
            var logger = new CapturingLogger();
            var store = new FurionSandboxAuditStore(directory, logger);

            await Assert.That(store.Record(NewEntry("Plugins.Install", "demo"))).IsFalse()
                .Because("a failed audit write must be reported to the caller.");
            await Assert.That(logger.Messages).IsNotEmpty()
                .Because("a failed audit write must be logged on the host.");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证审计文件不可读时查询端点返回 503
    /// </summary>
    [Test]
    public async Task Audits_UnreadableStore_Returns503()
    {
        var directory = CreateTempDirectory();
        try
        {
            _ = Directory.CreateDirectory(Path.Combine(directory, FurionSandboxAuditStore.FileName));
            var store = new FurionSandboxAuditStore(directory);
            var controller = new PluginsController(
                new StubPluginAdministration { RunningRecords = [], InstalledRecords = [] },
                new StubManifestLocalizer(),
                new HttpContextAccessor { HttpContext = new DefaultHttpContext() },
                auditStore: store);

            var result = controller.Audits();

            var unavailable = await Assert.That(result).IsTypeOf<StatusCodeResult>();
            await Assert.That(((StatusCodeResult)unavailable!).StatusCode).IsEqualTo(StatusCodes.Status503ServiceUnavailable)
                .Because("an unreadable audit store must not look like an empty audit log.");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证审计文件被外部删除或替换后重新收紧权限
    /// </summary>
    [Test]
    public async Task AuditStore_ExternalDeleteOrReplace_ReappliesOwnerOnlyPermissions()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            var path = Path.Combine(directory, FurionSandboxAuditStore.FileName);
            await Assert.That(store.Record(NewEntry("Plugins.Enable", "first"))).IsTrue();
            await AssertOwnerOnlyAsync(path);

            File.Delete(path);
            await File.WriteAllTextAsync(path, "recreated" + Environment.NewLine);
            RelaxPermissions(path);
            await Assert.That(store.Record(NewEntry("Plugins.Disable", "second"))).IsTrue();
            await AssertOwnerOnlyAsync(path);

            var replacement = Path.Combine(directory, "replacement.tmp");
            await File.WriteAllTextAsync(replacement, "replaced" + Environment.NewLine);
            RelaxPermissions(replacement);
            File.Move(replacement, path, overwrite: true);
            await Assert.That(store.Record(NewEntry("Plugins.Reload", "third"))).IsTrue();
            await AssertOwnerOnlyAsync(path);
            await Assert.That(store.Recent(1)[0].Action).IsEqualTo("Plugins.Reload");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证审计记录按从新到旧读取
    /// </summary>
    [Test]
    public async Task AuditStore_RecordAndRecent_ReturnsNewestFirst()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            store.Record(NewEntry("Plugins.Enable", "first"));
            store.Record(NewEntry("Plugins.Disable", "second"));

            var entries = store.Recent(1);

            await Assert.That(entries.Count).IsEqualTo(1);
            await Assert.That(entries[0].Action).IsEqualTo("Plugins.Disable");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证被拒绝的管理写操作也落一条持久审计
    /// </summary>
    [Test]
    public async Task DeniedManagementWrite_WritesPersistentAudit()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            var filter = new FurionSandboxAuditAttribute();
            var context = CreateHttpContext(store, "operator-1", "POST");
            var actionContext = CreateActionContext(context);
            var executing = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());
            var executed = new ActionExecutedContext(actionContext, [], new object())
            {
                Result = new ObjectResult(null) { StatusCode = StatusCodes.Status403Forbidden }
            };

            await filter.OnActionExecutionAsync(executing, () => Task.FromResult(executed));

            var entries = store.Recent();
            await Assert.That(entries.Count).IsEqualTo(1).Because("a denied management write must be persisted");
            await Assert.That(entries[0].Outcome).IsEqualTo(FurionSandboxAuditStore.DeniedOutcome);
            await Assert.That(entries[0].StatusCode).IsEqualTo(StatusCodes.Status403Forbidden);
            await Assert.That(entries[0].Operator).IsEqualTo("operator-1");
            await Assert.That(entries[0].Action).IsEqualTo("Plugins.Install");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证服务端错误写操作落 <c>Faulted</c> 结果
    /// </summary>
    /// <remarks>
    /// 5xx 按失败结果记录，不归拒绝。
    /// </remarks>
    [Test]
    public async Task ServerErrorManagementWrite_WritesFaultedAudit()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            var filter = new FurionSandboxAuditAttribute();
            var context = CreateHttpContext(store, "operator-1", "POST");
            var actionContext = CreateActionContext(context);
            var executing = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());
            var executed = new ActionExecutedContext(actionContext, [], new object())
            {
                Result = new ObjectResult(null) { StatusCode = StatusCodes.Status500InternalServerError }
            };

            await filter.OnActionExecutionAsync(executing, () => Task.FromResult(executed));

            var entries = store.Recent();
            await Assert.That(entries.Count).IsEqualTo(1).Because("a server error on a management write must be persisted");
            await Assert.That(entries[0].Outcome).IsEqualTo(FurionSandboxAuditStore.FaultedOutcome)
                .Because("a 5xx response is a fault, not a denial.");
            await Assert.That(entries[0].StatusCode).IsEqualTo(StatusCodes.Status500InternalServerError);
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证 GET 请求不落管理审计
    /// </summary>
    [Test]
    public async Task ReadOnlyRequest_IsNotAudited()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            var filter = new FurionSandboxAuditAttribute();
            var context = CreateHttpContext(store, "operator-1", "GET");
            var actionContext = CreateActionContext(context);
            var executing = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());

            await filter.OnActionExecutionAsync(executing, () => Task.FromResult(new ActionExecutedContext(actionContext, [], new object())));

            await Assert.That(store.Recent().Count).IsEqualTo(0);
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证安装结果记录操作链的最终插件
    /// </summary>
    [Test]
    public async Task PackageOperationResult_RecordsFinalPluginAsTarget()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            var filter = new FurionSandboxAuditAttribute();
            var context = CreateHttpContext(store, "operator-1", "POST");
            var actionContext = CreateActionContext(context);
            var executing = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());
            var executed = new ActionExecutedContext(actionContext, [], new object())
            {
                Result = new OkObjectResult(new FurionSandboxOperationResult(["dependency", "target-plugin"]))
            };

            await filter.OnActionExecutionAsync(executing, () => Task.FromResult(executed));

            var entries = store.Recent();
            await Assert.That(entries.Count).IsEqualTo(1);
            await Assert.That(entries[0].Action).IsEqualTo("Plugins.Install");
            await Assert.That(entries[0].Target).IsEqualTo("target-plugin");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证路由目标里的控制字符落盘前被净化
    /// </summary>
    [Test]
    public async Task Audit_ControlCharactersInRouteTarget_ArePersistedSanitized()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            var filter = new FurionSandboxAuditAttribute();
            var context = CreateHttpContext(store, "operator-1", "POST");
            var actionContext = CreateActionContext(context);
            actionContext.RouteData.Values["id"] = "target\nid";
            var executing = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());
            var executed = new ActionExecutedContext(actionContext, [], new object()) { Result = new NoContentResult() };

            await filter.OnActionExecutionAsync(executing, () => Task.FromResult(executed));

            var entries = store.Recent();
            await Assert.That(entries.Count).IsEqualTo(1);
            await Assert.That(entries[0].Target).IsEqualTo("targetid")
                .Because("control characters in client-controlled targets must not be persisted.");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证批准受信作者时把指纹记进目标
    /// </summary>
    [Test]
    public async Task ApproveTrustedAuthor_PersistsFingerprintAsTarget()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            var filter = new FurionSandboxAuditAttribute();
            var context = CreateHttpContext(store, "operator-1", "POST");
            var actionContext = CreateActionContext(context);
            var executing = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());
            var fingerprint = new string('A', 64);
            var executed = new ActionExecutedContext(actionContext, [], new object())
            {
                Result = new OkObjectResult(new FurionSandboxTrustedAuthorRow(fingerprint, "signer", "admin", "operator-1"))
            };

            await filter.OnActionExecutionAsync(executing, () => Task.FromResult(executed));

            var entries = store.Recent();
            await Assert.That(entries.Count).IsEqualTo(1);
            await Assert.That(entries[0].Target).IsEqualTo(fingerprint)
                .Because("the approved author fingerprint must be recorded as the audit target.");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证冲突响应中的插件标识写进目标
    /// </summary>
    [Test]
    public async Task TrustDenial_RecordsDeniedPluginAsTarget()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            var filter = new FurionSandboxAuditAttribute();
            var context = CreateHttpContext(store, "operator-1", "POST");
            var actionContext = CreateActionContext(context);
            var executing = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());
            var executed = new ActionExecutedContext(actionContext, [], new object())
            {
                Result = new ConflictObjectResult(
                    new FurionSandboxTrustDenial("target-plugin", "fingerprint", "signer", "plugin.trust_untrusted", "untrusted"))
            };

            await filter.OnActionExecutionAsync(executing, () => Task.FromResult(executed));

            var entries = store.Recent();
            await Assert.That(entries.Count).IsEqualTo(1);
            await Assert.That(entries[0].Target).IsEqualTo("target-plugin");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证应用设置写入落固定目标标识
    /// </summary>
    [Test]
    public async Task AppSettingsWrite_RecordsGlobalResourceAsTarget()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            var filter = new FurionSandboxAuditAttribute();
            var context = CreateHttpContext(store, "operator-1", "PUT");
            var actionContext = CreateActionContext(context, "AppSettings", "Write");
            var executing = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());
            var executed = new ActionExecutedContext(actionContext, [], new object()) { Result = new OkObjectResult(null) };

            await filter.OnActionExecutionAsync(executing, () => Task.FromResult(executed));

            var entries = store.Recent();
            await Assert.That(entries.Count).IsEqualTo(1);
            await Assert.That(entries[0].Action).IsEqualTo("AppSettings.Write");
            await Assert.That(entries[0].Target).IsEqualTo("apps/settings")
                .Because("a global settings write has no route id but must still name its target");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证全局单例写操作抛异常时仍落固定目标标识
    /// </summary>
    [Test]
    public async Task GlobalSingletonWrite_ExceptionStillRecordsTarget()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            var filter = new FurionSandboxAuditAttribute();
            var context = CreateHttpContext(store, "operator-1", "PUT");
            var actionContext = CreateActionContext(context, "FrontendScripts", "Write");
            var executing = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());

            _ = await Assert.ThrowsAsync<InvalidOperationException>(
                () => filter.OnActionExecutionAsync(executing, () => throw new InvalidOperationException("boom")));

            var entries = store.Recent();
            await Assert.That(entries.Count).IsEqualTo(1);
            await Assert.That(entries[0].Outcome).IsEqualTo(FurionSandboxAuditStore.FaultedOutcome);
            await Assert.That(entries[0].Target).IsEqualTo("frontend/scripts")
                .Because("a failed global write must still name the resource being modified");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证前端脚本写入落固定目标标识
    /// </summary>
    [Test]
    public async Task FrontendScriptsWrite_RecordsGlobalResourceAsTarget()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            var filter = new FurionSandboxAuditAttribute();
            var context = CreateHttpContext(store, "operator-1", "PUT");
            var actionContext = CreateActionContext(context, "FrontendScripts", "Write");
            var executing = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());
            var executed = new ActionExecutedContext(actionContext, [], new object()) { Result = new OkObjectResult(null) };

            await filter.OnActionExecutionAsync(executing, () => Task.FromResult(executed));

            var entries = store.Recent();
            await Assert.That(entries.Count).IsEqualTo(1);
            await Assert.That(entries[0].Action).IsEqualTo("FrontendScripts.Write");
            await Assert.That(entries[0].Target).IsEqualTo("frontend/scripts");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证强制内存回收落固定目标标识
    /// </summary>
    [Test]
    public async Task HostMemoryCollect_RecordsGlobalResourceAsTarget()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            var filter = new FurionSandboxAuditAttribute();
            var context = CreateHttpContext(store, "operator-1", "POST");
            var actionContext = CreateActionContext(context, "HostMemory", "Collect");
            var executing = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());
            var executed = new ActionExecutedContext(actionContext, [], new object()) { Result = new OkObjectResult(null) };

            await filter.OnActionExecutionAsync(executing, () => Task.FromResult(executed));

            var entries = store.Recent();
            await Assert.That(entries.Count).IsEqualTo(1);
            await Assert.That(entries[0].Action).IsEqualTo("HostMemory.Collect");
            await Assert.That(entries[0].Target).IsEqualTo("host/memory");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证审计查询端点返回已落盘记录
    /// </summary>
    [Test]
    public async Task Audits_ReturnsStoredEntries()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            store.Record(NewEntry("Plugins.Enable", "demo"));
            var controller = new PluginsController(
                new StubPluginAdministration { RunningRecords = [], InstalledRecords = [] },
                new StubManifestLocalizer(),
                new HttpContextAccessor { HttpContext = new DefaultHttpContext() },
                auditStore: store);

            var result = controller.Audits();

            var ok = await Assert.That(result).IsTypeOf<OkObjectResult>();
            var entries = (IReadOnlyList<FurionSandboxAuditEntry>)((OkObjectResult)ok!).Value!;
            await Assert.That(entries.Count).IsEqualTo(1);
            await Assert.That(entries[0].Target).IsEqualTo("demo");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证控制器已记录审计时过滤器跳过重复记录
    /// </summary>
    [Test]
    public async Task ControllerOwnedAudit_IsSkippedByFilter()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            var filter = new FurionSandboxAuditAttribute();
            var context = CreateHttpContext(store, "operator-1", "POST");
            context.Items[FurionSandboxAuditAttribute.ControllerAuditOwnedItemKey] = true;
            var actionContext = CreateActionContext(context);
            var executing = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());
            var executed = new ActionExecutedContext(actionContext, [], new object()) { Result = new OkObjectResult(null) };

            await filter.OnActionExecutionAsync(executing, () => Task.FromResult(executed));

            await Assert.That(store.Recent().Count).IsEqualTo(0)
                .Because("the controller records the restart audit itself");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证审计标记只作用于当前请求
    /// </summary>
    [Test]
    public async Task ControllerOwnedAudit_DoesNotAffectOtherRequests()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            var filter = new FurionSandboxAuditAttribute();
            var ownedContext = CreateHttpContext(store, "operator-1", "POST");
            ownedContext.Items[FurionSandboxAuditAttribute.ControllerAuditOwnedItemKey] = true;
            var ownedActionContext = CreateActionContext(ownedContext);
            await filter.OnActionExecutionAsync(
                new ActionExecutingContext(ownedActionContext, [], new Dictionary<string, object?>(), new object()),
                () => Task.FromResult(new ActionExecutedContext(ownedActionContext, [], new object()) { Result = new OkObjectResult(null) }));

            var otherContext = CreateHttpContext(store, "operator-2", "POST");
            var otherActionContext = CreateActionContext(otherContext);
            await filter.OnActionExecutionAsync(
                new ActionExecutingContext(otherActionContext, [], new Dictionary<string, object?>(), new object()),
                () => Task.FromResult(new ActionExecutedContext(otherActionContext, [], new object()) { Result = new OkObjectResult(null) }));

            var entries = store.Recent();
            await Assert.That(entries.Count).IsEqualTo(1)
                .Because("the skip marker is per request and must not suppress other requests");
            await Assert.That(entries[0].Operator).IsEqualTo("operator-2");
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 生成一条审计记录
    /// </summary>
    /// <param name="action">动作名</param>
    /// <param name="target">目标</param>
    /// <returns>审计记录</returns>
    private static FurionSandboxAuditEntry NewEntry(string action, string target)
        => new(DateTimeOffset.UtcNow, "operator-1", action, target, FurionSandboxAuditStore.SucceededOutcome, StatusCodes.Status200OK, "request-1");

    /// <summary>
    /// 生成带审计存储与操作者的上下文
    /// </summary>
    /// <param name="store">审计存储</param>
    /// <param name="operatorName">操作者</param>
    /// <param name="method">HTTP 方法</param>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext CreateHttpContext(FurionSandboxAuditStore store, string operatorName, string method)
    {
        var services = new ServiceCollection().AddSingleton(store).BuildServiceProvider();
        return new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, operatorName)], "test")),
            Request = { Method = method }
        };
    }

    /// <summary>
    /// 生成控制器动作上下文
    /// </summary>
    /// <param name="httpContext">HTTP 上下文</param>
    /// <param name="controller">控制器名，默认插件控制器</param>
    /// <param name="action">动作名，默认安装</param>
    /// <returns>动作上下文</returns>
    private static ActionContext CreateActionContext(DefaultHttpContext httpContext, string controller = "Plugins", string action = "Install")
    {
        var descriptor = new ControllerActionDescriptor { ControllerName = controller, ActionName = action };
        descriptor.RouteValues["controller"] = controller;
        descriptor.RouteValues["action"] = action;
        return new ActionContext(httpContext, new RouteData(), descriptor);
    }

    /// <summary>
    /// 放宽文件权限
    /// </summary>
    /// <param name="path">文件路径</param>
    private static void RelaxPermissions(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }
    }

    /// <summary>
    /// 校验文件访问权限已收紧
    /// </summary>
    /// <param name="path">文件路径</param>
    private static async Task AssertOwnerOnlyAsync(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            await AssertWindowsOwnerOnlyDaclAsync(path);
            return;
        }

        await Assert.That(File.GetUnixFileMode(path)).IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    /// <summary>
    /// 校验 Windows 文件访问规则
    /// </summary>
    /// <param name="path">文件路径</param>
    [SupportedOSPlatform("windows")]
    private static async Task AssertWindowsOwnerOnlyDaclAsync(string path)
    {
        var security = new FileInfo(path).GetAccessControl();
        var identities = security
            .GetAccessRules(includeExplicit: true, includeInherited: false, targetType: typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Select(rule => (SecurityIdentifier)rule.IdentityReference)
            .ToArray();

        await Assert.That(security.AreAccessRulesProtected).IsTrue().Because("the audit file must not inherit broad access rules");
        await Assert.That(identities).DoesNotContain(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null));
        await Assert.That(identities).DoesNotContain(new SecurityIdentifier(WellKnownSidType.WorldSid, null));
        await Assert.That(identities).Contains(WindowsIdentity.GetCurrent().User!);
    }

    /// <summary>
    /// 创建临时目录
    /// </summary>
    /// <remarks>
    /// 用完由调用方删除。
    /// </remarks>
    /// <returns>目录路径</returns>
    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-sandbox-audit-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>
    /// 记录错误日志的日志器
    /// </summary>
    private sealed class CapturingLogger : ILogger<FurionSandboxAuditStore>
    {
        /// <summary>
        /// 错误日志消息
        /// </summary>
        public List<string> Messages { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
            {
                Messages.Add(formatter(state, exception));
            }
        }
    }

    /// <summary>
    /// 删除临时目录
    /// </summary>
    /// <remarks>
    /// IO 与权限异常不抛出。
    /// </remarks>
    /// <param name="directory">目录路径</param>
    private static void DeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _ = exception;
        }
    }
}
