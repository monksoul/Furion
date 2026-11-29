// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;

namespace Furion.Tool.Tests;

/// <summary>
/// 公开权限码与错误码组合入口的跨程序集访问测试
/// </summary>
/// <remarks>
/// 本测试程序集与契约程序集之间没有 InternalsVisibleTo，调用公开组合入口的行为必须与第三方插件一致。
/// </remarks>
public sealed class FurionPluginNamespacesCrossAssemblyTests
{
    /// <summary>
    /// 验证无内部可见性授权时公开组合入口仍可用
    /// </summary>
    /// <returns>组合后的权限码与错误码</returns>
    [Test]
    public async Task Qualify_FromAssemblyWithoutInternalsAccess_ReturnsQualifiedCodes()
    {
        var permission = FurionPluginNamespaces.Prefix("acme-demo", "read");
        var error = FurionPluginNamespaces.Prefix("acme-demo", "operation_failed");
        var alreadyQualified = FurionPluginNamespaces.Prefix("acme-demo", "acme-demo.read");

        await Assert.That(permission).IsEqualTo("acme-demo.read");
        await Assert.That(error).IsEqualTo("acme-demo.operation_failed");
        await Assert.That(alreadyQualified).IsEqualTo("acme-demo.read");
    }
}
