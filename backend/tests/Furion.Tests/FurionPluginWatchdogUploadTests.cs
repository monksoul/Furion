// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 看门狗对慢速上传请求体的测试
/// </summary>
/// <remarks>
/// 客户端仍在上传时不计入插件调用限时，连续一个限时没有读取才判定超时。
/// 含上传在内的总等待有上限，超出即判定超时。
/// </remarks>
public sealed class FurionPluginWatchdogUploadTests
{
    /// <summary>
    /// 验证慢速上传期间不被判定超时
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GuardHttpRequestAsync_SlowUpload_CompletesWithoutTimeout(CancellationToken cancellationToken)
    {
        var pluginId = "slow-upload-" + Guid.NewGuid().ToString("N");
        try
        {
            var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
            context.Request.Body = new MemoryStream(new byte[32]);

            var guarded = await FurionPluginWatchdog.GuardHttpRequestAsync(
                context,
                () => DrainSlowlyAsync(context.Request.Body, TimeSpan.FromMilliseconds(15), cancellationToken),
                TimeSpan.FromMilliseconds(100),
                pluginId,
                NullLogger.Instance,
                TimeProvider.System).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

            await Assert.That(guarded).IsTrue()
                .Because("a client that keeps delivering the request body must not be reported as a plugin timeout.");
        }
        finally
        {
            FurionInvocationTimeoutQuarantine.Remove(pluginId);
        }
    }

    /// <summary>
    /// 验证上传中断后判定超时
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GuardHttpRequestAsync_StalledUpload_TimesOut(CancellationToken cancellationToken)
    {
        var pluginId = "stalled-upload-" + Guid.NewGuid().ToString("N");
        var stalled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
            context.Request.Body = new MemoryStream(new byte[32]);

            var guarded = await FurionPluginWatchdog.GuardHttpRequestAsync(
                context,
                async () =>
                {
                    await context.Request.Body.ReadAtLeastAsync(new byte[1], 1, throwOnEndOfStream: false, cancellationToken);
                    await stalled.Task;
                },
                TimeSpan.FromMilliseconds(100),
                pluginId,
                NullLogger.Instance,
                TimeProvider.System).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

            await Assert.That(guarded).IsFalse()
                .Because("a handler that stops reading the request body for a whole timeout window is stalled.");
        }
        finally
        {
            stalled.TrySetResult();
            FurionInvocationTimeoutQuarantine.Remove(pluginId);
        }
    }

    /// <summary>
    /// 验证持续上传超出总等待上限后判定超时
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GuardHttpRequestAsync_EndlessUpload_StopsAtTotalWait(CancellationToken cancellationToken)
    {
        var pluginId = "endless-upload-" + Guid.NewGuid().ToString("N");
        try
        {
            var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
            context.Request.Body = new MemoryStream(new byte[4096]);

            var guarded = await FurionPluginWatchdog.GuardHttpRequestAsync(
                context,
                () => DrainSlowlyAsync(context.Request.Body, TimeSpan.FromMilliseconds(15), cancellationToken),
                TimeSpan.FromMilliseconds(100),
                pluginId,
                NullLogger.Instance,
                TimeProvider.System,
                maximumTimeout: TimeSpan.FromMilliseconds(400)).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

            await Assert.That(guarded).IsFalse()
                .Because("the total wait including the upload must stay bounded.");
        }
        finally
        {
            FurionInvocationTimeoutQuarantine.Remove(pluginId);
        }
    }

    /// <summary>
    /// 验证超时后还原原始请求体
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GuardHttpRequestAsync_Timeout_RestoresRequestBody(CancellationToken cancellationToken)
    {
        var pluginId = "restore-request-body-" + Guid.NewGuid().ToString("N");
        var original = new MemoryStream(new byte[32]);
        var stalled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
            context.Request.Body = original;

            var guarded = await FurionPluginWatchdog.GuardHttpRequestAsync(
                context,
                async () =>
                {
                    await context.Request.Body.ReadAtLeastAsync(new byte[1], 1, throwOnEndOfStream: false, CancellationToken.None);
                    await stalled.Task;
                },
                TimeSpan.FromMilliseconds(100),
                pluginId,
                NullLogger.Instance,
                TimeProvider.System).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

            await Assert.That(guarded).IsFalse();
            await Assert.That(ReferenceEquals(context.Request.Body, original)).IsTrue()
                .Because("the request body wrapper must be removed when the guarded handler times out.");
        }
        finally
        {
            stalled.TrySetResult();
            FurionInvocationTimeoutQuarantine.Remove(pluginId);
        }
    }

    /// <summary>
    /// 按慢速客户端节奏读空请求体
    /// </summary>
    /// <param name="body">请求体流</param>
    /// <param name="interval">两次读取的间隔</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task DrainSlowlyAsync(Stream body, TimeSpan interval,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[1];
        while (await body.ReadAtLeastAsync(buffer, 1, throwOnEndOfStream: false, cancellationToken) > 0)
        {
            await Task.Delay(interval, cancellationToken);
        }
    }
}
