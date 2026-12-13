// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Residue;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 认证面残留探针测试
/// </summary>
public sealed class FurionAuthenticationResidueProbeTests
{
    /// <summary>
    /// 验证没有认证登记时不报告残留
    /// </summary>
    [Test]
    public async Task Inspect_NoRegistration_ReturnsNull()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var context = new AssemblyLoadContext("furion-residue-clean-test", isCollectible: true);
        try
        {
            var probe = new FurionAuthenticationResidueProbe(services);
            var leak = probe.Inspect("acme-auth", new WeakReference<AssemblyLoadContext>(context));

            await Assert.That(leak).IsNull();
        }
        finally
        {
            context.Unload();
        }
    }
}
