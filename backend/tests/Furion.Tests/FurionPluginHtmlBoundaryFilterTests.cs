// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Mvc.Views;
using Furion.Web.Pipeline;

namespace Furion.Tests;

/// <summary>
/// 插件视图 HTML 边界改写的测试
/// </summary>
/// <remarks>
/// 根槽视图的公开前缀不带重复斜杠。
/// </remarks>
public sealed class FurionPluginHtmlBoundaryFilterTests
{
    /// <summary>
    /// 验证根槽视图前缀只含单个斜杠
    /// </summary>
    [Test]
    public async Task RootMountViewPrefix_IsSingleSlash()
    {
        var rootPrefix = FurionPluginHtmlBoundaryFilter.CombinePrefix(string.Empty, string.Empty);
        var pluginPrefix = FurionPluginHtmlBoundaryFilter.CombinePrefix(string.Empty, "furion/demo");

        await Assert.That(rootPrefix).IsEmpty();
        await Assert.That(rootPrefix).DoesNotContain("//");
        await Assert.That(pluginPrefix).IsEqualTo("/furion/demo");

        var rewritten = FurionPluginHtmlBoundaryRewriter.Rewrite("<a href=\"/Page/About\">About</a>", "/furion", rootPrefix, string.Empty);
        await Assert.That(rewritten).Contains("href=\"/Page/About\"")
            .Because("a root-slot view address must not become protocol-relative with a double slash.");
    }
}
