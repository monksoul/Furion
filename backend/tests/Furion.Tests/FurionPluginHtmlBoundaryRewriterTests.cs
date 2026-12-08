// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Pipeline;

namespace Furion.Tests;

/// <summary>
/// 插件视图 HTML 出站地址改写测试
/// </summary>
/// <remarks>
/// 根视角地址按属性引号形式、srcset 候选、CSS url 全覆盖。
/// 脚本正文与注释里的同形文本不被改写。
/// </remarks>
public sealed class FurionPluginHtmlBoundaryRewriterTests
{
    /// <summary>
    /// 改写时使用的大脑路由前缀
    /// </summary>
    private const string RoutePrefix = "/furion";

    /// <summary>
    /// 改写时使用的插件公开前缀
    /// </summary>
    private const string PluginPrefix = "/furion/views-plugin";

    /// <summary>
    /// 验证双引号属性地址补插件前缀
    /// </summary>
    [Test]
    public async Task Rewrite_DoubleQuotedAttributes_StitchesPluginPrefix()
    {
        var html = Rewrite("<a href=\"/Page/About\">a</a><img src=\"/a.png\"><form action=\"/save\"></form>");

        await Assert.That(html).Contains("href=\"/furion/views-plugin/Page/About\"");
        await Assert.That(html).Contains("src=\"/furion/views-plugin/a.png\"");
        await Assert.That(html).Contains("action=\"/furion/views-plugin/save\"");
    }

    /// <summary>
    /// 验证单引号属性同样被改写
    /// </summary>
    [Test]
    public async Task Rewrite_SingleQuotedAttributes_StitchesPluginPrefix()
    {
        var html = Rewrite("<a href='/Page/About'>a</a><img src='/a.png'><form action='/save'></form>");

        await Assert.That(html).Contains("href='/furion/views-plugin/Page/About'");
        await Assert.That(html).Contains("src='/furion/views-plugin/a.png'");
        await Assert.That(html).Contains("action='/furion/views-plugin/save'");
    }

    /// <summary>
    /// 验证无引号属性同样被改写
    /// </summary>
    [Test]
    public async Task Rewrite_UnquotedAttributes_StitchesPluginPrefix()
    {
        var html = Rewrite("<a href=/Page/About>a</a><img src=/a.png><form action=/save></form>");

        await Assert.That(html).Contains("href=/furion/views-plugin/Page/About");
        await Assert.That(html).Contains("src=/furion/views-plugin/a.png");
        await Assert.That(html).Contains("action=/furion/views-plugin/save");
    }

    /// <summary>
    /// 验证 formaction 与 poster 被改写
    /// </summary>
    [Test]
    public async Task Rewrite_FormActionAndPoster_StitchesPluginPrefix()
    {
        var html = Rewrite("<button formaction=\"/submit\">go</button><video poster=\"/cover.png\"></video>");

        await Assert.That(html).Contains("formaction=\"/furion/views-plugin/submit\"");
        await Assert.That(html).Contains("poster=\"/furion/views-plugin/cover.png\"");
    }

    /// <summary>
    /// 验证 srcset 每个候选地址都被改写
    /// </summary>
    [Test]
    public async Task Rewrite_SrcSet_StitchesEveryCandidate()
    {
        var html = Rewrite("<img srcset=\"/a-1x.png 1x, /a-2x.png 2x\">");

        await Assert.That(html).Contains("/furion/views-plugin/a-1x.png 1x");
        await Assert.That(html).Contains("/furion/views-plugin/a-2x.png 2x");
    }

    /// <summary>
    /// 验证 CSS url 根视角地址被改写且数据地址原样放行
    /// </summary>
    [Test]
    public async Task Rewrite_CssUrl_StitchesRootRelativeOnly()
    {
        var html = Rewrite("<style>.a{background:url(/bg.png)}.b{background:url(\"data:image/png;base64,AA\")}</style>");

        await Assert.That(html).Contains("url(/furion/views-plugin/bg.png)");
        await Assert.That(html).Contains("url(\"data:image/png;base64,AA\")");
    }

    /// <summary>
    /// 验证 imagesrcset 被改写，内联事件与模板/预格式化区不被改写
    /// </summary>
    [Test]
    public async Task Rewrite_ImageSrcSetAndInlineHandlers_AreHandled()
    {
        var html = Rewrite(
            "<img imagesrcset=\"/a-1x.png 1x, /a-2x.png 2x\">" +
            "<button onclick=\"location.href='/inline'\">go</button>" +
            "<pre><a href=\"/pre\">p</a></pre>" +
            "<template><a href=\"/template\">t</a></template>" +
            "<a href=\"/real\">r</a>");

        await Assert.That(html).Contains("imagesrcset=\"/furion/views-plugin/a-1x.png 1x, /furion/views-plugin/a-2x.png 2x\"");
        await Assert.That(html).Contains("onclick=\"location.href='/inline'\"")
            .Because("inline event handler text is not an address attribute.");
        await Assert.That(html).Contains("<pre><a href=\"/pre\">p</a></pre>");
        await Assert.That(html).Contains("<template><a href=\"/template\">t</a></template>");
        await Assert.That(html).Contains("href=\"/furion/views-plugin/real\"");
    }

    /// <summary>
    /// 验证脚本与注释里的同形文本不被改写
    /// </summary>
    [Test]
    public async Task Rewrite_ScriptAndComment_AreNotRewritten()
    {
        var html = Rewrite("<script>var href = \"/Page/About\";</script><!-- <a href=\"/Comment\"></a> --><a href=\"/Real\">a</a>");

        await Assert.That(html).Contains("<script>var href = \"/Page/About\";</script>");
        await Assert.That(html).Contains("<!-- <a href=\"/Comment\"></a> -->");
        await Assert.That(html).Contains("href=\"/furion/views-plugin/Real\"");
    }

    /// <summary>
    /// 验证脚本开始标签的 src 会被改写而脚本体仍不参与改写
    /// </summary>
    [Test]
    public async Task Rewrite_ScriptSrc_RewritesStartTagOnly()
    {
        var html = Rewrite("<script src=\"/scripts/app.js\">var href = \"/Body\";</script><a href=\"/Page\">a</a>");

        await Assert.That(html).Contains("src=\"/furion/views-plugin/scripts/app.js\"");
        await Assert.That(html).Contains("var href = \"/Body\";");
        await Assert.That(html).Contains("href=\"/furion/views-plugin/Page\"");
    }

    /// <summary>
    /// 调用改写器
    /// </summary>
    /// <param name="html">原始 HTML</param>
    /// <returns>改写后的 HTML</returns>
    private static string Rewrite(string html) =>
        FurionPluginHtmlBoundaryRewriter.Rewrite(html, RoutePrefix, PluginPrefix, string.Empty);
}
