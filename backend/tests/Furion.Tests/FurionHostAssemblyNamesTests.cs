// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;

namespace Furion.Tests;

/// <summary>
/// 宿主框架程序集名单一来源测试
/// </summary>
/// <remarks>
/// 框架程序集名集中在 <see cref="FurionHostAssemblyNames"/>，契约程序集名由当前加载程序集派生。
/// </remarks>
public sealed class FurionHostAssemblyNamesTests
{
    /// <summary>
    /// 验证框架程序集名集合由契约程序集派生且只有一份来源
    /// </summary>
    [Test]
    public async Task FrameworkAssemblies_DerivedFromContractAssemblies()
    {
        var abstractionsName = typeof(FurionDefaults).Assembly.GetName().Name;

        await Assert.That(FurionHostAssemblyNames.FrameworkAssemblies).Contains(FurionHostAssemblyNames.BrainAssemblyName);
        await Assert.That(FurionHostAssemblyNames.FrameworkAssemblies).Contains(FurionHostAssemblyNames.HostingAssemblyName);
        await Assert.That(FurionHostAssemblyNames.FrameworkAssemblies).Contains(abstractionsName!);
        await Assert.That(FurionHostAssemblyNames.AbstractionsAssemblyName).IsEqualTo(abstractionsName);
        await Assert.That(FurionHostAssemblyNames.FrameworkAssemblies.Count).IsEqualTo(3);

        await Assert.That(FurionHostAssemblyNames.IsFrameworkAssembly("Furion")).IsTrue();
        await Assert.That(FurionHostAssemblyNames.IsFrameworkAssembly("Furion.Hosting")).IsTrue();
        await Assert.That(FurionHostAssemblyNames.IsFrameworkAssembly("Furion.Identity")).IsFalse();
        await Assert.That(FurionHostAssemblyNames.IsHostMechanismAssembly("Furion.Hosting")).IsTrue();
        await Assert.That(FurionHostAssemblyNames.IsHostMechanismAssembly(abstractionsName)).IsFalse();
    }
}
