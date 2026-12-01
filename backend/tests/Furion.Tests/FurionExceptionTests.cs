// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 业务异常错误码格式测试
/// </summary>
/// <remarks>
/// 错误码只允许小写蛇形分段，段与段之间用一个点分隔。
/// 单段短码供插件在边界拼接插件标识。
/// </remarks>
public sealed class FurionExceptionTests
{
    /// <summary>
    /// 验证非法错误码在构造期被拒绝
    /// </summary>
    /// <param name="code">非法错误码</param>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("Plugin.Failed")]
    [Arguments("plugin failure")]
    [Arguments("plugin..failed")]
    [Arguments(".plugin")]
    [Arguments("plugin.")]
    [Arguments("1plugin.failed")]
    [Arguments("plugin-failed")]
    public async Task Constructor_InvalidCode_Throws(string code)
        => await Assert.That(() => new TestException(code)).ThrowsExactly<ArgumentException>();

    /// <summary>
    /// 验证错误码为空时抛出参数空异常
    /// </summary>
    [Test]
    public async Task Constructor_NullCode_ThrowsArgumentNullException()
        => await Assert.That(() => new TestException(null!)).ThrowsExactly<ArgumentNullException>();

    /// <summary>
    /// 验证合法短码与分段码原样保留
    /// </summary>
    /// <param name="code">合法错误码</param>
    [Test]
    [Arguments("name_conflict")]
    [Arguments("plugin.activation_failed")]
    [Arguments("user.username_conflict")]
    [Arguments("a.b_c2")]
    public async Task Constructor_ValidCode_PreservesCode(string code)
        => await Assert.That(new TestException(code).Code).IsEqualTo(code);

    /// <summary>
    /// 测试用业务异常
    /// </summary>
    /// <param name="code">错误码</param>
    private sealed class TestException(string code) : FurionException(code, "message");
}
