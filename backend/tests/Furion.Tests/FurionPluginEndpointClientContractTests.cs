// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 端点调用公开面形状测试
/// </summary>
/// <remarks>
/// 契约只保留返回 <see cref="HttpClient" /> 的入口，不另设 <c>SendAsync</c> 发送方法。
/// </remarks>
public sealed class FurionPluginEndpointClientContractTests
{
    /// <summary>
    /// 验证接口只暴露命名客户端入口
    /// </summary>
    [Test]
    public async Task Interface_ExposesOnlyGetClient()
    {
        var methods = typeof(IFurionPluginEndpointClient)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(static method => method.Name)
            .ToArray();

        await Assert.That(methods).IsEquivalentTo(["GetClient"], CollectionOrdering.Matching);
        await Assert.That(typeof(IFurionPluginEndpointClient).GetMethod("SendAsync")).IsNull()
            .Because("callers must use the native HttpClient returned by GetClient instead of a mirrored SendAsync.");
    }
}
