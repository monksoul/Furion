// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;

namespace Furion.Tests;

/// <summary>
/// 请求验签与插件互调随机串预算隔离的测试
/// </summary>
/// <remarks>
/// 两个协议各用一份记录，一方被灌满不影响另一方。
/// </remarks>
public sealed class FurionRequestNonceStoreIsolationTests
{
    /// <summary>
    /// 验证请求验签灌满随机串记录后插件互调仍能通过
    /// </summary>
    [Test]
    public async Task PluginCallBudget_NotExhaustedByRequestSignatureFlood()
    {
        var options = new FurionOptions();
        var requestSignature = new FurionRequestSignatureNonceStore(new FurionRequestNonceStore(options: options, maxEntries: 4));
        var pluginCall = new FurionPluginCallNonceStore(new FurionRequestNonceStore(options: options, maxEntries: 4));

        for (var index = 0; index < 4; index++)
        {
            await Assert.That(requestSignature.TryConsume($"flood-{index}", 60, $"signature-{index}")).IsFalse();
        }

        await Assert.That(requestSignature.TryConsume("flood-overflow", 60, "signature-overflow")).IsTrue()
            .Because("the request signature budget is full after the flood.");
        await Assert.That(pluginCall.TryConsume("plugin-call", 60, "interop")).IsFalse()
            .Because("the plugin call nonce budget must not be exhausted by request signature traffic.");
    }
}
