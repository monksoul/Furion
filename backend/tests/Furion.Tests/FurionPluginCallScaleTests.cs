// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 插件互调并发规模测试
/// </summary>
/// <remarks>
/// 一千个插件端点、一万次并发调用，全部经真实请求管线并校验目标路径与调用方。
/// </remarks>
[Category(FurionTestCategories.Scale)]
public sealed class FurionPluginCallScaleTests
{
    /// <summary>
    /// 验证一千个插件上的一万次并发互调全部成功且无丢失
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task ThousandPlugins_ConcurrentTenThousandCalls_AllRoutedAndNoLoss(CancellationToken cancellationToken)
    {
        var (app, pluginIds) = await PluginScaleHost.BootAsync(1_000, "/whoami", interopOnly: true, cancellationToken);
        try
        {
            var registry = app.Services.GetRequiredService<FurionDynamicServiceRegistry>();
            var callers = pluginIds[..100];
            var clients = callers
                .Select(caller => (Caller: caller,
                    Client: (IFurionPluginEndpointClient)registry.ResolveForConsumer(typeof(IFurionPluginEndpointClient), caller)!))
                .ToArray();

            var stopwatch = Stopwatch.StartNew();
            var calls = Enumerable.Range(0, 10_000).Select(async index =>
            {
                var caller = clients[index % clients.Length];
                var targetIndex = (index * 7) % pluginIds.Length;
                if (pluginIds[targetIndex] == caller.Caller)
                {
                    targetIndex = (targetIndex + 1) % pluginIds.Length;
                }

                var target = pluginIds[targetIndex];
                var response = await caller.Client.GetAsync<string>(target, "whoami", cancellationToken);
                return (Target: target, Caller: caller.Caller, Response: response);
            });

            var results = await Task.WhenAll(calls);
            stopwatch.Stop();
            foreach (var result in results)
            {
                await Assert.That(result.Response).IsEqualTo("/furion/" + result.Target + "/whoami|" + result.Caller);
            }

            await Assert.That(results.Length).IsEqualTo(10_000);
            await Assert.That(stopwatch.Elapsed).IsLessThan(TimeSpan.FromSeconds(120))
                .Because($"ten thousand concurrent plugin calls took {stopwatch.Elapsed.TotalSeconds:F1}s");
        }
        finally
        {
            await app.StopBoundedAsync();
            await app.DisposeAsync();
        }
    }
}
