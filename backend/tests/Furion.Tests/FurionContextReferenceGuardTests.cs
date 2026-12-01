// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 待回收插件装载上下文弱引用守卫的测试
/// </summary>
/// <remarks>
/// 只对可回收装载上下文挂弱引用，非可回收上下文与缺失程序集返回为空。
/// 用独立编译的 DTO 程序集在两种装载上下文里分别加载。
/// </remarks>
public sealed class FurionContextReferenceGuardTests
{
    /// <summary>
    /// 验证缺失程序集时返回为空
    /// </summary>
    [Test]
    public async Task CreateContextReference_NullAssembly_ReturnsNull()
    {
        await Assert.That(FurionPluginRegistry.CreateContextReference(null)).IsNull();
    }

    /// <summary>
    /// 验证非可回收装载上下文不挂弱引用
    /// </summary>
    [Test]
    public async Task CreateContextReference_NonCollectibleContext_ReturnsNull()
    {
        using var fixture = new PluginDtoFixture();
        var context = new GuardLoadContext(collectible: false);
        var assembly = context.LoadFromAssemblyPath(fixture.AssemblyPath);

        await Assert.That(context.IsCollectible).IsFalse();
        await Assert.That(FurionPluginRegistry.CreateContextReference(assembly)).IsNull();
    }

    /// <summary>
    /// 验证可回收装载上下文挂弱引用且指向这个上下文
    /// </summary>
    [Test]
    public async Task CreateContextReference_CollectibleContext_ReturnsTrackingReference()
    {
        using var fixture = new PluginDtoFixture();
        var context = new GuardLoadContext(collectible: true);
        var assembly = context.LoadFromAssemblyPath(fixture.AssemblyPath);

        var reference = FurionPluginRegistry.CreateContextReference(assembly);

        await Assert.That(reference).IsNotNull();
        await Assert.That(reference.TryGetTarget(out var tracked)).IsTrue();
        await Assert.That(tracked).IsSameReferenceAs(context);

        context.Unload();
    }

    /// <summary>
    /// 测试用装载上下文
    /// </summary>
    /// <remarks>
    /// 按构造参数决定是否可回收，<c>Load</c> 返回为空，共享运行时程序集由默认上下文解析。
    /// </remarks>
    /// <param name="collectible">是否可回收</param>
    private sealed class GuardLoadContext(bool collectible)
        : AssemblyLoadContext("context-reference-guard-" + Guid.NewGuid().ToString("N"), isCollectible: collectible)
    {
        /// <inheritdoc />
        protected override Assembly? Load(AssemblyName assemblyName) => null;

        /// <inheritdoc />
        protected override IntPtr LoadUnmanagedDll(string unmanagedDllName) => IntPtr.Zero;
    }
}
