// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules.Activation;
using Furion.Plugins.Manifest;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;

namespace Furion.Tests;

/// <summary>
/// 根槽插件中间件与宿主端点隔离的测试
/// </summary>
/// <remarks>
/// 根槽前缀为空串，只能包裹归属该插件的端点，不能包裹宿主端点或其他插件端点。
/// </remarks>
public sealed class FurionRootPluginHostIsolationTests
{
    /// <summary>
    /// 宿主端点不被根槽插件中间件包裹
    /// </summary>
    [Test]
    public async Task HostEndpoint_IsNotWrappedByRootPluginMiddleware()
    {
        var rootRan = false;
        var nextRan = false;
        var table = CreateRootTable(() => rootRan = true);
        var anchor = CreateAnchor(table, () => nextRan = true);
        var context = new DefaultHttpContext();
        context.Request.Path = "/host/ping";
        context.SetEndpoint(new Endpoint(static _ => Task.CompletedTask, new EndpointMetadataCollection(), "host"));

        await anchor.InvokeAsync(context);

        await Assert.That(rootRan).IsFalse();
        await Assert.That(nextRan).IsTrue();
    }

    /// <summary>
    /// 根槽插件自己的端点仍被该插件中间件包裹
    /// </summary>
    [Test]
    public async Task RootPluginOwnEndpoint_IsWrappedByRootPluginMiddleware()
    {
        var rootRan = false;
        var nextRan = false;
        var table = CreateRootTable(() => rootRan = true);
        var anchor = CreateAnchor(table, () => nextRan = true);
        var context = new DefaultHttpContext();
        context.Request.Path = "/root-page";
        context.SetEndpoint(new Endpoint(
            static _ => Task.CompletedTask,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata("root-plugin", Mount: FurionPluginMountSlot.Root)),
            "root-plugin"));

        await anchor.InvokeAsync(context);

        await Assert.That(rootRan).IsTrue();
        await Assert.That(nextRan).IsTrue();
    }

    /// <summary>
    /// 创建根槽插件中间件登记表
    /// </summary>
    /// <param name="mark">根插件中间件执行标记</param>
    /// <returns>中间件登记表</returns>
    private static FurionPluginPipelineTable CreateRootTable(Action mark)
    {
        var table = new FurionPluginPipelineTable();
        Func<RequestDelegate, RequestDelegate> component = next => async context =>
        {
            mark();
            await next(context);
        };
        table.Set("root-plugin", FurionPluginMountSlot.Root, FurionDefaults.RoutePrefix, [component]);
        return table;
    }

    /// <summary>
    /// 创建锚点中间件
    /// </summary>
    /// <param name="table">中间件登记表</param>
    /// <param name="mark">后续管道执行标记</param>
    /// <returns>锚点中间件</returns>
    private static FurionPluginPipelineAnchorMiddleware CreateAnchor(FurionPluginPipelineTable table, Action mark)
        => new(
            context =>
            {
                mark();
                return Task.CompletedTask;
            },
            table,
            new FurionOptions(),
            NullLoggerFactory.Instance);
}
