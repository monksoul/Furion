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
using System.Security.Claims;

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
                    new FurionSandboxTrustDenial("target-plugin", "fingerprint", "signer", "plugin.signature.untrusted", "untrusted"))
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
    /// <returns>动作上下文</returns>
    private static ActionContext CreateActionContext(DefaultHttpContext httpContext)
    {
        var descriptor = new ControllerActionDescriptor { ControllerName = "Plugins", ActionName = "Install" };
        descriptor.RouteValues["controller"] = "Plugins";
        descriptor.RouteValues["action"] = "Install";
        return new ActionContext(httpContext, new RouteData(), descriptor);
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
