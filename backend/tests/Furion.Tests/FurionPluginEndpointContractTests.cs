// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Tests;

/// <summary>
/// 插件端点载荷来源互斥契约测试
/// </summary>
/// <remarks>
/// 端点三种来源中，处理器、文件、文本必须恰好声明一种。
/// </remarks>
public sealed class FurionPluginEndpointContractTests
{
    /// <summary>
    /// 验证多来源与无来源端点被拒且单来源判出类型
    /// </summary>
    [Test]
    public async Task Endpoint_MultiSource_Rejected()
    {
        var multiple = new FurionPluginEndpoint
        {
            Method = "GET",
            Path = "/multi",
            Handler = "Demo.Endpoint:Hello",
            File = "web/multi.html"
        };
        var none = new FurionPluginEndpoint { Method = "GET", Path = "/none" };
        var single = new FurionPluginEndpoint { Method = "GET", Path = "/text", Text = "ok" };

        await Assert.That(multiple.Kind).IsEqualTo(FurionPluginEndpointKind.Unknown);
        await Assert.That(() => multiple.Validate()).ThrowsExactly<InvalidOperationException>();
        await Assert.That(() => none.Validate()).ThrowsExactly<InvalidOperationException>();
        await Assert.That(single.Kind).IsEqualTo(FurionPluginEndpointKind.Text);
        await Assert.That(() => single.Validate()).ThrowsNothing();
    }
}
