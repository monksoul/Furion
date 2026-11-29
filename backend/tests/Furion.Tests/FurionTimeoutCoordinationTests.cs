// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Http.Features;

namespace Furion.Tests;

/// <summary>
/// 原生限时与看门狗的超时协调测试
/// </summary>
/// <remarks>
/// 完整 504 写出后连接保持，不发生 Abort。
/// 看门狗读到原生已写标记时让位。
/// </remarks>
public sealed class FurionTimeoutCoordinationTests
{
    /// <summary>
    /// 验证响应已开始后原生限时不 abort 连接
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task NativeTimeout_AfterResponseStarted_DoesNotAbortConnection(CancellationToken cancellationToken)
    {
        var policy = FurionRequestTimeoutPolicies.Create("demo", TimeSpan.FromSeconds(1));
        var lifetime = new RecordingLifetimeFeature();
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());
        context.Features.Set<IHttpRequestLifetimeFeature>(lifetime);

        var writeTimeoutResponse = policy.WriteTimeoutResponse!;
        await writeTimeoutResponse(context);

        await Assert.That(lifetime.Aborted).IsFalse()
            .Because("a started response must not be aborted by the native timeout policy after the 504 was written elsewhere");
        await Assert.That(context.Items.ContainsKey(FurionTimeoutCoordination.NativeTimeoutResponseItemKey)).IsTrue();
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>
    /// 验证看门狗读到原生已写 504 后不 abort 连接
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Watchdog_AfterNativeTimeoutWritten_DoesNotAbortConnection(CancellationToken cancellationToken)
    {
        var lifetime = new RecordingLifetimeFeature();
        var context = new DefaultHttpContext();
        context.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());
        context.Features.Set<IHttpRequestLifetimeFeature>(lifetime);
        context.Items[FurionTimeoutCoordination.NativeTimeoutResponseItemKey] = true;
        var hang = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var completed = await FurionPluginWatchdog.GuardHttpRequestAsync(context, () => hang.Task,
            TimeSpan.FromMilliseconds(60), "timeout-coordination", NullLogger.Instance, TimeProvider.System)
            .WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await Assert.That(completed).IsFalse();
        await Assert.That(lifetime.Aborted).IsFalse()
            .Because("the watchdog must stand down when the native timeout already produced a complete 504 response");
        hang.TrySetResult();
    }

    /// <summary>
    /// 记录是否被 abort 的请求生命周期特性
    /// </summary>
    private sealed class RecordingLifetimeFeature : IHttpRequestLifetimeFeature
    {
        /// <summary>
        /// 是否已 abort
        /// </summary>
        public bool Aborted { get; private set; }

        /// <inheritdoc />
        public CancellationToken RequestAborted { get; set; }

        /// <inheritdoc />
        public void Abort() => Aborted = true;
    }

    /// <summary>
    /// 声明响应已开始的响应特性
    /// </summary>
    private sealed class StartedResponseFeature : IHttpResponseFeature
    {
        /// <inheritdoc />
        public int StatusCode { get; set; } = StatusCodes.Status200OK;

        /// <inheritdoc />
        public string? ReasonPhrase { get; set; }

        /// <inheritdoc />
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();

        /// <inheritdoc />
        public Stream Body { get; set; } = new MemoryStream();

        /// <inheritdoc />
        public bool HasStarted => true;

        /// <inheritdoc />
        public void OnStarting(Func<object, Task> callback, object state)
        {
        }

        /// <inheritdoc />
        public void OnCompleted(Func<object, Task> callback, object state)
        {
        }
    }
}
