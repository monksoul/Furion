// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 原生控制器选项测试
/// </summary>
/// <remarks>
/// 覆盖缺省谓词词汇表、路由模板与谓词映射表的校验。
/// 大脑配置里控制器选项为空或非法时同样被拒绝。
/// </remarks>
public sealed class FurionControllerOptionsTests
{
    /// <summary>
    /// 验证缺省值对齐原生谓词词汇表
    /// </summary>
    [Test]
    public async Task Defaults_FollowNativeVerbVocabulary()
    {
        var options = new FurionControllerOptions();

        options.Validate();
        await Assert.That(options.DefaultVerb).IsEqualTo(string.Empty);
        await Assert.That(options.ControllerRouteTemplate).IsEqualTo("[controller]");
        await Assert.That(options.ActionRouteTemplate).IsEqualTo("[action]");
        await Assert.That(options.VerbMap).Count().IsEqualTo(17);
        await Assert.That(options.VerbMap["Get"]).IsEqualTo("GET");
        await Assert.That(options.VerbMap["get"]).IsEqualTo("GET");
        await Assert.That(options.VerbMap["Find"]).IsEqualTo("GET");
        await Assert.That(options.VerbMap["Fetch"]).IsEqualTo("GET");
        await Assert.That(options.VerbMap["Query"]).IsEqualTo("GET");
        await Assert.That(options.VerbMap["Post"]).IsEqualTo("POST");
        await Assert.That(options.VerbMap["Add"]).IsEqualTo("POST");
        await Assert.That(options.VerbMap["Create"]).IsEqualTo("POST");
        await Assert.That(options.VerbMap["Insert"]).IsEqualTo("POST");
        await Assert.That(options.VerbMap["Submit"]).IsEqualTo("POST");
        await Assert.That(options.VerbMap["Put"]).IsEqualTo("PUT");
        await Assert.That(options.VerbMap["Update"]).IsEqualTo("PUT");
        await Assert.That(options.VerbMap["Delete"]).IsEqualTo("DELETE");
        await Assert.That(options.VerbMap["Remove"]).IsEqualTo("DELETE");
        await Assert.That(options.VerbMap["Clear"]).IsEqualTo("DELETE");
        await Assert.That(options.VerbMap["Patch"]).IsEqualTo("PATCH");
        await Assert.That(options.VerbMap["Head"]).IsEqualTo("HEAD");
        await Assert.That(options.VerbMap["Options"]).IsEqualTo("OPTIONS");
    }

    /// <summary>
    /// 验证默认谓词为空时被接受
    /// </summary>
    /// <param name="defaultVerb">默认谓词取值</param>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    public void Validate_BlankDefaultVerb_IsAllowed(string defaultVerb)
    {
        var options = new FurionControllerOptions { DefaultVerb = defaultVerb };

        options.Validate();
    }

    /// <summary>
    /// 验证控制器路由模板为空时抛出参数异常
    /// </summary>
    [Test]
    public async Task Validate_BlankControllerRouteTemplate_ThrowsArgumentException()
    {
        var options = new FurionControllerOptions { ControllerRouteTemplate = " " };

        var exception = (await Assert.That(() => options.Validate()).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("ControllerRouteTemplate");
    }

    /// <summary>
    /// 验证动作路由模板为空时抛出参数异常
    /// </summary>
    [Test]
    public async Task Validate_BlankActionRouteTemplate_ThrowsArgumentException()
    {
        var options = new FurionControllerOptions { ActionRouteTemplate = " " };

        var exception = (await Assert.That(() => options.Validate()).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("ActionRouteTemplate");
    }

    /// <summary>
    /// 验证谓词映射表非法条目在配置期被拒绝
    /// </summary>
    [Test]
    public async Task SetVerb_InvalidEntries_ThrowArgumentException()
    {
        var blankKey = new FurionControllerOptions();
        var exception = (await Assert.That(() => blankKey.SetVerb(" ", "GET")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("prefix");

        var blankValue = new FurionControllerOptions();
        var exception2 = (await Assert.That(() => blankValue.SetVerb("Get", " ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("method");

        var emptyMap = new FurionControllerOptions();
        emptyMap.ClearVerbs();
        emptyMap.Validate();
    }

    /// <summary>
    /// 验证大脑配置中的原生控制器选项为空时被拒绝
    /// </summary>
    [Test]
    public async Task FurionOptions_NullControllers_SetterThrowsWithParamName()
    {
        var exception = (await Assert.That(() => new FurionOptions { Controllers = null! }).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("Controllers");
    }

    /// <summary>
    /// 验证大脑配置逐项校验原生控制器选项
    /// </summary>
    [Test]
    public async Task FurionOptions_InvalidControllers_ThrowsArgumentException()
    {
        var options = new FurionOptions { Controllers = { ControllerRouteTemplate = " " } };

        var exception = (await Assert.That(() => options.Validate()).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("ControllerRouteTemplate");
    }
}
