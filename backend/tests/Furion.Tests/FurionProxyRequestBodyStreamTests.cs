// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;

namespace Furion.Tests;

/// <summary>
/// 进程型插件代理请求体所有权测试
/// </summary>
/// <remarks>
/// 代理借用入站请求体转发，释放转发内容时不得处置入站请求体，否则代理之后的读取全部失效。
/// </remarks>
public sealed class FurionProxyRequestBodyStreamTests
{
    /// <summary>
    /// 验证转发内容释放后入站请求体仍可读且内容一致
    /// </summary>
    [Test]
    public async Task Proxy_DoesNotDisposeInboundRequestBody()
    {
        byte[] payload = [1, 2, 3, 4, 5];
        var inbound = new MemoryStream(payload);
        using var content = new StreamContent(new FurionProxyRequestBodyStream(inbound));

        var forwarded = await content.ReadAsByteArrayAsync();
        await Assert.That(forwarded).IsEquivalentTo(payload);

        content.Dispose();

        await Assert.That(inbound.CanRead).IsTrue()
            .Because("Disposing the forwarded content must not dispose the inbound request body owned by the host.");
        inbound.Position = 0;
        var reread = new byte[payload.Length];
        await Assert.That(await inbound.ReadAsync(reread)).IsEqualTo(payload.Length);
        await Assert.That(reread).IsEquivalentTo(payload);
    }
}
