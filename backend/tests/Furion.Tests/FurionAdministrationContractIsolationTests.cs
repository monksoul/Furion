// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 管理面契约对消费方插件的隔离测试
/// </summary>
/// <remarks>
/// 受保护的管理面契约不能从键控解析、复数解析或可解析判定中获得。
/// 已获管理面授权的插件可以解析。
/// </remarks>
public sealed class FurionAdministrationContractIsolationTests
{
    /// <summary>
    /// 管理面测试契约
    /// </summary>
    private interface IAdministrationProbeContract;

    /// <summary>
    /// 管理面测试契约实现
    /// </summary>
    private sealed class AdministrationProbeContract : IAdministrationProbeContract;

    /// <summary>
    /// 验证键控解析不返回受保护的管理面契约
    /// </summary>
    [Test]
    public async Task GetKeyedService_ProtectedAdministrationContract_ReturnsNull()
    {
        var service = new AdministrationProbeContract();
        using var provider = new ServiceCollection()
            .AddKeyedSingleton<IAdministrationProbeContract>("admin", service)
            .BuildServiceProvider();
        var scope = CreateScope(provider, static type => type == typeof(IAdministrationProbeContract));

        var resolved = scope.GetKeyedService(typeof(IAdministrationProbeContract), "admin");

        await Assert.That(resolved).IsNull();
    }

    /// <summary>
    /// 验证复数解析不聚合受保护的管理面契约
    /// </summary>
    [Test]
    public async Task GetService_EnumerableOfProtectedContract_IsEmpty()
    {
        var service = new AdministrationProbeContract();
        using var provider = new ServiceCollection().BuildServiceProvider();
        var scope = CreateScope(provider, static type => type == typeof(IAdministrationProbeContract), crossAll: _ => [service]);

        var resolved = scope.GetService(typeof(IEnumerable<IAdministrationProbeContract>));

        await Assert.That(resolved is null || ((Array)resolved).Length == 0).IsTrue();
    }

    /// <summary>
    /// 验证可解析判定不报告受保护的管理面契约
    /// </summary>
    [Test]
    public async Task IsService_ProtectedAdministrationContract_ReturnsFalse()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        var scope = CreateScope(provider, static type => type == typeof(IAdministrationProbeContract));

        await Assert.That(scope.IsService(typeof(IAdministrationProbeContract))).IsFalse();
    }

    /// <summary>
    /// 验证已获管理面授权的插件仍可解析受保护契约
    /// </summary>
    [Test]
    public async Task GetKeyedService_GrantedAdministration_ReturnsInstance()
    {
        var service = new AdministrationProbeContract();
        using var provider = new ServiceCollection()
            .AddKeyedSingleton<IAdministrationProbeContract>("admin", service)
            .BuildServiceProvider();
        var scope = CreateScope(provider, static type => type == typeof(IAdministrationProbeContract), granted: true);

        var resolved = scope.GetKeyedService(typeof(IAdministrationProbeContract), "admin");

        await Assert.That(resolved).IsSameReferenceAs(service);
    }

    /// <summary>
    /// 创建带管理面保护判定的受限视图
    /// </summary>
    /// <param name="provider">插件自有服务提供器</param>
    /// <param name="isProtected">管理面契约判定</param>
    /// <param name="granted">是否已获管理面授权，默认假</param>
    /// <param name="crossAll">跨插件复数解析委托，默认空</param>
    /// <returns>受限视图</returns>
    private static FurionPluginServiceScope CreateScope(IServiceProvider provider, Func<Type, bool> isProtected, bool granted = false, Func<Type, IEnumerable<object>>? crossAll = null) =>
        new(
            "consumer-plugin",
            () => provider,
            provider,
            grantPluginAdministration: granted,
            crossPluginResolver: static (_, _) => null,
            crossPluginResolveAll: crossAll is null ? null : (type, _) => crossAll(type),
            isProtectedAdministrationContract: isProtected);
}
