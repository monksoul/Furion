// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 插件身份提供器的构造与查询测试
/// </summary>
/// <remarks>
/// 服务提供器为空时构造函数抛出参数空异常。
/// 插件标识为空时查询抛出参数空异常，只含空白时抛出参数异常。
/// </remarks>
public sealed class FurionPluginIdentityProviderTests
{
    /// <summary>
    /// 验证空服务提供器抛出参数空异常
    /// </summary>
    [Test]
    public async Task Constructor_NullServices_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => new FurionPluginIdentityProvider(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("services");
    }

    /// <summary>
    /// 验证按插件标识获取身份
    /// </summary>
    [Test]
    public async Task Get_ReturnsIdentityWithPluginId()
    {
        using var testContext = new RegistryTestContext();
        using var services = new ServiceCollection().AddSingleton<IFurionPluginRegistry>(testContext.Registry).BuildServiceProvider();
        var provider = new FurionPluginIdentityProvider(services);

        var identity = provider.Get("demo");

        await Assert.That(identity.PluginId).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证空白插件标识抛出参数异常
    /// </summary>
    [Test]
    public async Task Get_BlankPluginId_ThrowsArgumentException()
    {
        using var testContext = new RegistryTestContext();
        using var services = new ServiceCollection().AddSingleton<IFurionPluginRegistry>(testContext.Registry).BuildServiceProvider();
        var provider = new FurionPluginIdentityProvider(services);

        var exception = (await Assert.That(() => provider.Get(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
    }
}
