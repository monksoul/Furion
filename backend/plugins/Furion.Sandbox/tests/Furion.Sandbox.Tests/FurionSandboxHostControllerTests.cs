// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting;
using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Furion.Sandbox.Security;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Claims;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 宿主生命周期控制器测试
/// </summary>
/// <remarks>
/// 重启受理回 202，立即失败回 503 并带出原因。
/// 两种结果都要留下管理审计。
/// </remarks>
public sealed class FurionSandboxHostControllerTests
{
    /// <summary>
    /// 验证新实例已拉起时返回 202 且标记已重启
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Restart_Succeeded_Returns202(CancellationToken cancellationToken)
    {
        var controller = Create(new StubHostLifecycle { Result = new FurionRestartResult(true, null) });

        var result = await controller.Restart(cancellationToken);

        var objectResult = (await Assert.That(result).IsTypeOf<ObjectResult>())!;
        await Assert.That(objectResult.StatusCode).IsEqualTo(202);
        var body = (await Assert.That(objectResult.Value).IsTypeOf<FurionSandboxHostRestartResult>())!;
        await Assert.That(body.Restarted).IsTrue();
        await Assert.That(body.FailureReason).IsNull();
    }

    /// <summary>
    /// 验证拉起失败时返回 503 并带出失败原因
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Restart_Failed_Returns503WithReason(CancellationToken cancellationToken)
    {
        var controller = Create(new StubHostLifecycle { Result = new FurionRestartResult(false, "process path unavailable") });

        var result = await controller.Restart(cancellationToken);

        var objectResult = (await Assert.That(result).IsTypeOf<ObjectResult>())!;
        await Assert.That(objectResult.StatusCode).IsEqualTo(503);
        var body = (await Assert.That(objectResult.Value).IsTypeOf<FurionSandboxHostRestartResult>())!;
        await Assert.That(body.Restarted).IsFalse();
        await Assert.That(body.FailureReason).IsEqualTo("process path unavailable");
    }

    /// <summary>
    /// 验证慢重启先返回 202，后台完成后再写最终审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Restart_SlowLifecycle_Returns202AndAuditsFinalResult(CancellationToken cancellationToken)
    {
        var loggerFactory = new CapturingLoggerFactory();
        var lifecycle = new StubHostLifecycle { Pending = new TaskCompletionSource<FurionRestartResult>(TaskCreationOptions.RunContinuationsAsynchronously) };
        var controller = Create(lifecycle, loggerFactory);

        var result = await controller.Restart(cancellationToken);

        var objectResult = (await Assert.That(result).IsTypeOf<ObjectResult>())!;
        await Assert.That(objectResult.StatusCode).IsEqualTo(202);
        await Assert.That(loggerFactory.Messages("Furion.Sandbox.Administration.Audit")).IsEmpty()
            .Because("a restart must write exactly one audit entry, at its final outcome, instead of an accepted placeholder");

        lifecycle.Pending.SetResult(new FurionRestartResult(true, null));
        await TestWait.WaitUntilAsync(
            () => loggerFactory.Messages("Furion.Sandbox.Administration.Audit").Count >= 1,
            TimeSpan.FromSeconds(5),
            cancellationToken);

        await Assert.That(loggerFactory.Messages("Furion.Sandbox.Administration.Audit").Count).IsEqualTo(1);
        await Assert.That(loggerFactory.Messages("Furion.Sandbox.Administration.Audit")[0]).Contains("restarted");
    }

    /// <summary>
    /// 验证慢重启完成后审计保留原操作者与追踪标识
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Restart_SlowLifecycle_CapturesOperatorAndTraceBeforeRequestEnds(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-sandbox-restart-identity-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            var lifecycle = new StubHostLifecycle { Pending = new TaskCompletionSource<FurionRestartResult>(TaskCreationOptions.RunContinuationsAsynchronously) };
            var context = new DefaultHttpContext
            {
                TraceIdentifier = "trace-1",
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "operator-1")], "test"))
            };
            var accessor = new HttpContextAccessor { HttpContext = context };
            var controller = new HostController(lifecycle, accessor, loggerFactory: null, auditStore: store);

            var result = await controller.Restart(cancellationToken);
            await Assert.That((await Assert.That(result).IsTypeOf<ObjectResult>())!.StatusCode).IsEqualTo(StatusCodes.Status202Accepted);

            accessor.HttpContext = null;
            lifecycle.Pending.SetResult(new FurionRestartResult(true, null));
            await TestWait.WaitUntilAsync(
                () => store.Recent().Any(entry => entry.Outcome == FurionSandboxAuditStore.SucceededOutcome),
                TimeSpan.FromSeconds(5),
                cancellationToken);

            var final = store.Recent().First(entry => entry.Outcome == FurionSandboxAuditStore.SucceededOutcome);
            await Assert.That(final.Operator).IsEqualTo("operator-1")
                .Because("the background final audit must use the operator captured at request time");
            await Assert.That(final.RequestId).IsEqualTo("trace-1")
                .Because("the background final audit must keep the request trace id after the HttpContext is recycled");
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _ = exception;
            }
        }
    }

    /// <summary>
    /// 验证立即异常返回 503 并写审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Restart_ImmediateException_Returns503AndAuditsError(CancellationToken cancellationToken)
    {
        var loggerFactory = new CapturingLoggerFactory();
        var controller = Create(new StubHostLifecycle { Throw = new InvalidOperationException("boom") }, loggerFactory);

        var result = await controller.Restart(cancellationToken);

        var objectResult = (await Assert.That(result).IsTypeOf<ObjectResult>())!;
        await Assert.That(objectResult.StatusCode).IsEqualTo(503);
        var body = (await Assert.That(objectResult.Value).IsTypeOf<FurionSandboxHostRestartResult>())!;
        await Assert.That(body.FailureReason).IsEqualTo("boom");
        await Assert.That(loggerFactory.Messages("Furion.Sandbox.Administration.Audit").Count).IsGreaterThanOrEqualTo(1);
    }

    /// <summary>
    /// 验证重启使用独立权限 <c>host.restart</c>
    /// </summary>
    [Test]
    public async Task Restart_RequiresHostRestartPermission()
    {
        var attribute = (await Assert.That(typeof(HostController).GetCustomAttribute<FurionPermissionAttribute>()).IsTypeOf<FurionPermissionAttribute>())!;

        await Assert.That(attribute.Permission).IsEqualTo("host.restart");
    }

    /// <summary>
    /// 验证慢重启 202 后的最终结果落持久审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Restart_SlowLifecycle_PersistsFinalOutcomeAudit(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-sandbox-restart-audit-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        try
        {
            var store = new FurionSandboxAuditStore(directory);
            var lifecycle = new StubHostLifecycle { Pending = new TaskCompletionSource<FurionRestartResult>(TaskCreationOptions.RunContinuationsAsynchronously) };
            var controller = Create(lifecycle, loggerFactory: null, auditStore: store);

            var result = await controller.Restart(cancellationToken);

            var objectResult = (await Assert.That(result).IsTypeOf<ObjectResult>())!;
            await Assert.That(objectResult.StatusCode).IsEqualTo(StatusCodes.Status202Accepted);
            await Assert.That(store.Recent()).DoesNotContain(entry => entry.Outcome == "Accepted")
                .Because("the accepted placeholder is not part of the audit outcome vocabulary");

            lifecycle.Pending.SetResult(new FurionRestartResult(true, null));
            await TestWait.WaitUntilAsync(
                () => store.Recent().Any(entry => entry.Outcome == FurionSandboxAuditStore.SucceededOutcome),
                TimeSpan.FromSeconds(5),
                cancellationToken);

            await Assert.That(store.Recent().Count(entry => entry.Outcome == FurionSandboxAuditStore.SucceededOutcome)).IsEqualTo(1)
                .Because("one restart request must produce exactly one persisted audit entry");
            var final = store.Recent().First(entry => entry.Outcome == FurionSandboxAuditStore.SucceededOutcome);
            await Assert.That(final.Action).IsEqualTo("Host.Restart");
            await Assert.That(final.Target).IsEqualTo("host");
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _ = exception;
            }
        }
    }

    /// <summary>
    /// 验证重启成功与失败都写管理审计且带操作者
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Restart_WritesAdministrationAudit(CancellationToken cancellationToken)
    {
        var loggerFactory = new CapturingLoggerFactory();

        await Create(new StubHostLifecycle { Result = new FurionRestartResult(true, null) }, loggerFactory).Restart(cancellationToken);
        await Create(new StubHostLifecycle { Result = new FurionRestartResult(false, "boom") }, loggerFactory).Restart(cancellationToken);

        var audit = loggerFactory.Categories.Distinct(StringComparer.Ordinal).ToArray();
        await Assert.That(audit).IsEquivalentTo(["Furion.Sandbox.Administration.Audit"], CollectionOrdering.Matching);
        await Assert.That(loggerFactory.Messages("Furion.Sandbox.Administration.Audit")).Count().IsEqualTo(2);
        await Assert.That(loggerFactory.Messages("Furion.Sandbox.Administration.Audit")[0]).Contains("restart");
        await Assert.That(loggerFactory.Messages("Furion.Sandbox.Administration.Audit")[0]).Contains("restarted");
        await Assert.That(loggerFactory.Messages("Furion.Sandbox.Administration.Audit")[1]).Contains("failed");
        await Assert.That(loggerFactory.Messages("Furion.Sandbox.Administration.Audit")[0]).Contains("operator-1");
    }

    /// <summary>
    /// 组装被测控制器
    /// </summary>
    /// <param name="lifecycle">宿主生命周期桩</param>
    /// <param name="loggerFactory">日志工厂，默认空</param>
    /// <param name="auditStore">管理审计存储，默认空</param>
    /// <returns>控制器</returns>
    private static HostController Create(IFurionHostLifecycle lifecycle, ILoggerFactory? loggerFactory = null, FurionSandboxAuditStore? auditStore = null)
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(ClaimTypes.Name, "operator-1")], "test"))
        };

        return new HostController(lifecycle, new HttpContextAccessor { HttpContext = context }, loggerFactory, auditStore);
    }

    /// <summary>
    /// 记录日志消息的日志工厂
    /// </summary>
    private sealed class CapturingLoggerFactory : ILoggerFactory
    {
        /// <summary>
        /// 已创建的类别名称
        /// </summary>
        private readonly List<string> _categories = [];

        /// <summary>
        /// 各类别的日志消息
        /// </summary>
        private readonly ConcurrentDictionary<string, List<string>> _messages = new(StringComparer.Ordinal);

        /// <summary>
        /// 已创建的类别名称
        /// </summary>
        public IReadOnlyList<string> Categories => _categories;

        /// <summary>
        /// 取某个类别的日志消息
        /// </summary>
        /// <param name="category">类别名称</param>
        /// <returns>日志消息</returns>
        public IReadOnlyList<string> Messages(string category) => _messages.TryGetValue(category, out var list) ? list : [];

        /// <inheritdoc />
        public void AddProvider(ILoggerProvider provider)
        {
        }

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName)
        {
            _categories.Add(categoryName);
            return new CapturingLogger(categoryName, _messages);
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }

    /// <summary>
    /// 记录消息的日志器
    /// </summary>
    /// <param name="category">类别名称</param>
    /// <param name="messages">消息存储</param>
    private sealed class CapturingLogger(string category, ConcurrentDictionary<string, List<string>> messages) : ILogger
    {
        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => messages.GetOrAdd(category, static _ => []).Add(formatter(state, exception));
    }
}

/// <summary>
/// 测试用宿主生命周期桩
/// </summary>
internal sealed class StubHostLifecycle : IFurionHostLifecycle
{
    /// <summary>
    /// 重启返回的结果，默认未重启
    /// </summary>
    public FurionRestartResult Result { get; set; } = new(false, null);

    /// <summary>
    /// 未完成的重启任务，默认空
    /// </summary>
    /// <remarks>
    /// 非空时优先于 <see cref="Result" />。
    /// </remarks>
    public TaskCompletionSource<FurionRestartResult>? Pending { get; set; }

    /// <summary>
    /// 重启时抛出的异常，默认空
    /// </summary>
    public Exception? Throw { get; set; }

    /// <inheritdoc />
    public Task<FurionRestartResult> RestartAsync(CancellationToken cancellationToken = default)
        => Throw is not null
            ? Task.FromException<FurionRestartResult>(Throw)
            : Pending?.Task ?? Task.FromResult(Result);

    /// <inheritdoc />
    public Task<FurionRestartResult> StopAsync(CancellationToken cancellationToken = default) => Task.FromResult(Result);
}
