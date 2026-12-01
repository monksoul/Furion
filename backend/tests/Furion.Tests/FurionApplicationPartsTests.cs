// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace Furion.Tests;

/// <summary>
/// 插件应用部件管理测试
/// </summary>
/// <remarks>
/// 验证部件加入、去重、移除与 MVC 描述符刷新通知。
/// </remarks>
public sealed class FurionApplicationPartsTests
{
    /// <summary>
    /// 验证空参数被拒绝
    /// </summary>
    [Test]
    public async Task NullArgs_Throw()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();

        var exception = (await Assert.That(() => FurionApplicationParts.Add(null!, typeof(FurionApplicationPartsTests).Assembly)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("services");
        var exception2 = (await Assert.That(() => FurionApplicationParts.Add(provider, null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("assembly");
        var exception3 = (await Assert.That(() => FurionApplicationParts.Remove(null!, typeof(FurionApplicationPartsTests).Assembly)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("services");
        var exception4 = (await Assert.That(() => FurionApplicationParts.Remove(provider, null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception4.ParamName).IsEqualTo("assembly");
    }

    /// <summary>
    /// 验证宿主未使用 MVC 时无事可做
    /// </summary>
    [Test]
    public async Task WithoutManager_IsNoop()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        var manager = new ApplicationPartManager();
        using var withManager = new ServiceCollection().AddSingleton(manager).BuildServiceProvider();

        FurionApplicationParts.Add(provider, typeof(FurionApplicationPartsTests).Assembly);
        FurionApplicationParts.Remove(provider, typeof(FurionApplicationPartsTests).Assembly);
        FurionApplicationParts.Remove(withManager, typeof(FurionApplicationPartsTests).Assembly);

        await Assert.That(manager.ApplicationParts).IsEmpty();
    }

    /// <summary>
    /// 验证加入部件去重并触发描述符刷新
    /// </summary>
    [Test]
    public async Task Add_RegistersPartOnce_AndNotifies()
    {
        var manager = new ApplicationPartManager();
        using var changes = new FurionActionDescriptorChangeProvider();
        var provider = new ServiceCollection().AddSingleton(manager).AddSingleton(changes).BuildServiceProvider();

        var token = changes.GetChangeToken();
        FurionApplicationParts.Add(provider, typeof(FurionApplicationPartsTests).Assembly);
        FurionApplicationParts.Add(provider, typeof(FurionApplicationPartsTests).Assembly);

        await Assert.That(token.HasChanged).IsTrue();
        await Assert.That(manager.ApplicationParts).HasSingleItem();
        await Assert.That(manager.ApplicationParts[0].Name == typeof(FurionApplicationPartsTests).Assembly.GetName().Name).IsTrue();
    }

    /// <summary>
    /// 验证同一程序集登记到两个管理器时各自生效
    /// </summary>
    [Test]
    public async Task Add_SameAssemblyToTwoManagers_RegistersInEach()
    {
        var first = new ApplicationPartManager();
        using var firstProvider = new ServiceCollection().AddSingleton(first).AddSingleton(new FurionActionDescriptorChangeProvider()).BuildServiceProvider();
        var second = new ApplicationPartManager();
        using var secondProvider = new ServiceCollection().AddSingleton(second).AddSingleton(new FurionActionDescriptorChangeProvider()).BuildServiceProvider();

        FurionApplicationParts.Add(firstProvider, typeof(FurionOptions).Assembly);
        FurionApplicationParts.Add(secondProvider, typeof(FurionOptions).Assembly);

        await Assert.That(first.ApplicationParts).HasSingleItem();
        await Assert.That(second.ApplicationParts).HasSingleItem();
    }

    /// <summary>
    /// 验证移除部件并触发描述符刷新
    /// </summary>
    [Test]
    public async Task Remove_RemovesPartsByName_AndNotifies()
    {
        var manager = new ApplicationPartManager();
        using var changes = new FurionActionDescriptorChangeProvider();
        var provider = new ServiceCollection().AddSingleton(manager).AddSingleton(changes).BuildServiceProvider();
        FurionApplicationParts.Add(provider, typeof(FurionApplicationPartsTests).Assembly);
        FurionApplicationParts.Add(provider, typeof(FurionOptions).Assembly);

        var token = changes.GetChangeToken();
        FurionApplicationParts.Remove(provider, typeof(FurionApplicationPartsTests).Assembly);

        await Assert.That(token.HasChanged).IsTrue();
        var remaining = (await Assert.That(manager.ApplicationParts).HasSingleItem())!;
        await Assert.That(remaining.Name).IsEqualTo(typeof(FurionOptions).Assembly.GetName().Name);
    }
}

/// <summary>
/// 动态 MVC 操作描述变更提供器测试
/// </summary>
/// <remarks>
/// 发出通知后旧令牌变为已变更，再次取令牌得到新的未变更令牌。
/// </remarks>
public sealed class FurionActionDescriptorChangeProviderTests
{
    /// <summary>
    /// 验证通知触发变更令牌
    /// </summary>
    [Test]
    public async Task Notify_FiresChangeToken()
    {
        var provider = new FurionActionDescriptorChangeProvider();
        var token = provider.GetChangeToken();

        await Assert.That(token.HasChanged).IsFalse();
        provider.Notify();
        await Assert.That(token.HasChanged).IsTrue();
        await Assert.That(provider.GetChangeToken().HasChanged).IsFalse();
    }
}

/// <summary>
/// 操作描述集合同步重建测试
/// </summary>
/// <remarks>
/// 通知返回后描述符集合已重建。
/// </remarks>
public sealed class FurionActionDescriptorRefreshTests
{
    /// <summary>
    /// 验证通知返回后立即读到重建后的描述符集合
    /// </summary>
    [Test]
    public async Task Notify_RebuildsCollectionSynchronously_BeforeReadReturns()
    {
        var descriptors = new List<ActionDescriptor> { new ControllerActionDescriptor { DisplayName = "stub" } };
        var changeProvider = new FurionActionDescriptorChangeProvider();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMvcCore();
        services.AddSingleton<IActionDescriptorProvider>(new StubActionDescriptorProvider(() => descriptors));
        services.AddSingleton<IActionDescriptorChangeProvider>(changeProvider);
        using var provider = services.BuildServiceProvider();
        var collectionProvider = provider.GetRequiredService<IActionDescriptorCollectionProvider>();
        await Assert.That(collectionProvider.ActionDescriptors.Items).Contains(descriptor => descriptor.DisplayName == "stub");

        descriptors.Clear();
        changeProvider.Notify();

        await Assert.That(collectionProvider.ActionDescriptors.Items).DoesNotContain(descriptor => descriptor.DisplayName == "stub");
    }

    /// <summary>
    /// 按工厂返回当前操作描述的描述提供器替身
    /// </summary>
    /// <param name="factory">描述工厂</param>
    private sealed class StubActionDescriptorProvider(Func<IReadOnlyList<ActionDescriptor>> factory) : IActionDescriptorProvider
    {
        /// <inheritdoc />
        public int Order => 0;

        /// <inheritdoc />
        public void OnProvidersExecuting(ActionDescriptorProviderContext context)
        {
            foreach (var descriptor in factory())
            {
                context.Results.Add(descriptor);
            }
        }

        /// <inheritdoc />
        public void OnProvidersExecuted(ActionDescriptorProviderContext context)
        {
        }
    }
}
