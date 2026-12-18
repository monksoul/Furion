// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;

namespace Furion.Tests;

/// <summary>
/// 插件进程代理是否接管请求的测试
/// </summary>
/// <remarks>
/// 宿主已注册端点时本次请求不交给插件进程代理。
/// </remarks>
public sealed class FurionProxyEndpointPrecedenceTests
{
    /// <summary>
    /// 验证宿主端点存在时插件槽不得接管请求
    /// </summary>
    [Test]
    public async Task HostEndpointPresent_PluginSlotMustNotTakeOver()
    {
        var context = new DefaultHttpContext();
        context.SetEndpoint(new Endpoint(_ => Task.CompletedTask, new EndpointMetadataCollection(), "host-endpoint"));

        await Assert.That(FurionExternalProcessProxyMiddleware.CanForwardToPlugin(context)).IsFalse()
            .Because("a request matching a host endpoint must never be forwarded to a plugin process.");
    }

    /// <summary>
    /// 验证没有宿主端点时插件槽可以接管请求
    /// </summary>
    [Test]
    public async Task NoHostEndpoint_PluginSlotMayTakeOver()
    {
        var context = new DefaultHttpContext();

        await Assert.That(FurionExternalProcessProxyMiddleware.CanForwardToPlugin(context)).IsTrue()
            .Because("a request matching no host endpoint may be forwarded to a plugin process.");
    }

    /// <summary>
    /// 验证传入空上下文时抛出参数空异常
    /// </summary>
    [Test]
    public async Task NullContext_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => FurionExternalProcessProxyMiddleware.CanForwardToPlugin(null!))
            .ThrowsExactly<ArgumentNullException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("context");
    }
}
