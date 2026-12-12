// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;

namespace Furion.Tool.Tests;

/// <summary>
/// 公开权限码与错误码限定入口的跨程序集访问测试
/// </summary>
/// <remarks>
/// 本测试程序集与契约程序集之间没有 InternalsVisibleTo，公开限定入口对第三方插件同样可用。
/// </remarks>
public sealed class FurionPluginCodeQualifierCrossAssemblyTests
{
    /// <summary>
    /// 验证无内部可见性授权时公开限定入口仍可用
    /// </summary>
    /// <returns>限定后的权限码与错误码</returns>
    [Test]
    public async Task Qualify_FromAssemblyWithoutInternalsAccess_ReturnsQualifiedCodes()
    {
        var permission = FurionPluginCodeQualifier.Qualify("acme-demo", "read");
        var error = FurionPluginCodeQualifier.Qualify("acme-demo", "operation_failed");
        var alreadyQualified = FurionPluginCodeQualifier.Qualify("acme-demo", "acme-demo.read");

        await Assert.That(permission).IsEqualTo("acme-demo.read");
        await Assert.That(error).IsEqualTo("acme-demo.operation_failed");
        await Assert.That(alreadyQualified).IsEqualTo("acme-demo.read");
    }
}
