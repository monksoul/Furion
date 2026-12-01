// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 插件互调选项边界校验的测试
/// </summary>
/// <remarks>
/// 单次调用限时由统一限时按倍率放大，放大后不超过上限。
/// </remarks>
public sealed class FurionPluginCallOptionsTests
{
    /// <summary>
    /// 验证超大的调用限时在选项校验期被拒绝
    /// </summary>
    [Test]
    public async Task MaximumInvocationTimeout_OverflowRejected()
    {
        var options = new FurionOptions();
        options.PluginCall.InvocationTimeout = TimeSpan.MaxValue;

        var exception = (await Assert.That(() => options.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("InvocationTimeout");
        await Assert.That(exception.Message).Contains("InvocationTimeout");
    }
}
