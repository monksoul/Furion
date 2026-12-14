// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Hosting.Mvc.Views;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 反射缓存与动态服务桥接的弱引用测试
/// </summary>
[ClassDataSource<PluginDtoFixture>(Shared = SharedType.PerClass)]
public sealed class FurionCacheReflectionWeakKeyTests
{
    /// <summary>
    /// 插件数据传输类型程序集夹具
    /// </summary>
    private readonly PluginDtoFixture _fixture;

    /// <summary>
    /// 初始化弱键测试
    /// </summary>
    /// <param name="fixture">插件程序集夹具</param>
    public FurionCacheReflectionWeakKeyTests(PluginDtoFixture fixture)
    {
        _fixture = fixture;
    }

    /// <summary>
    /// 验证键字段缓存不持有插件上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task KeyFieldCache_PluginInstanceKey_DoesNotPinLoadContext(CancellationToken cancellationToken)
    {
        var weakContext = PopulateKeyFieldCache(_fixture.AssemblyPath);

        await AssertCollectedAsync(weakContext, cancellationToken);
    }

    /// <summary>
    /// 验证宿主实例字段缓存不持有插件上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HostInstanceFieldCache_PluginSingletonType_DoesNotPinLoadContext(CancellationToken cancellationToken)
    {
        var weakContext = PopulateHostInstanceFieldCache(_fixture.AssemblyPath);

        await AssertCollectedAsync(weakContext, cancellationToken);
    }

    /// <summary>
    /// 验证 MVC 实例字典字段缓存不持有插件上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task MvcInstanceFieldCache_PluginHostType_DoesNotPinLoadContext(CancellationToken cancellationToken)
    {
        var weakContext = PopulateMvcInstanceFieldCache(_fixture.AssemblyPath);

        await AssertCollectedAsync(weakContext, cancellationToken);
    }

    /// <summary>
    /// 验证动态服务桥接缓存随桥接释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DynamicServiceActivationCache_RemovedPlugin_DoesNotPinLoadContext(CancellationToken cancellationToken)
    {
        using var root = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        var weakContext = ResolveAndRemoveDynamicService(_fixture.AssemblyPath, registry);

        await AssertCollectedAsync(weakContext, cancellationToken);
    }

    /// <summary>
    /// 填充键字段缓存并返回上下文弱引用
    /// </summary>
    /// <param name="assemblyPath">插件程序集路径</param>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference PopulateKeyFieldCache(string assemblyPath)
    {
        var loadContext = new AssemblyLoadContext("weak-key-cache", isCollectible: true);
        var assembly = loadContext.LoadFromAssemblyPath(assemblyPath);
        var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
        var pluginInstance = Activator.CreateInstance(pluginType)!;
        _ = FurionCacheReflection.KeyReferencesContext(pluginInstance, loadContext);

        var weakContext = new WeakReference(loadContext);
        loadContext.Unload();
        return weakContext;
    }

    /// <summary>
    /// 扫描插件单例并返回上下文弱引用
    /// </summary>
    /// <param name="assemblyPath">插件程序集路径</param>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference PopulateHostInstanceFieldCache(string assemblyPath)
    {
        var loadContext = new AssemblyLoadContext("weak-host-field-cache", isCollectible: true);
        var assembly = loadContext.LoadFromAssemblyPath(assemblyPath);
        var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
        var services = new ServiceCollection();
        ((IList<ServiceDescriptor>)services).Add(ServiceDescriptor.Singleton(pluginType, Activator.CreateInstance(pluginType)!));
        using (var provider = services.BuildServiceProvider())
        {
            var result = FurionHostCacheEviction.Evict(provider, loadContext, TimeSpan.FromMilliseconds(500));
            if (result.InspectedObjects == 0)
            {
                throw new InvalidOperationException("The test plugin singleton was not reachable from the root service provider.");
            }
        }

        var weakContext = new WeakReference(loadContext);
        loadContext.Unload();
        return weakContext;
    }

    /// <summary>
    /// 扫描插件宿主对象并返回上下文弱引用
    /// </summary>
    /// <param name="assemblyPath">插件程序集路径</param>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference PopulateMvcInstanceFieldCache(string assemblyPath)
    {
        var loadContext = new AssemblyLoadContext("weak-mvc-field-cache", isCollectible: true);
        var assembly = loadContext.LoadFromAssemblyPath(assemblyPath);
        var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
        var pluginInstance = Activator.CreateInstance(pluginType)!;
        var cacheField = typeof(FurionMvcCacheAnchor).GetField("s_instanceDictionaryFields", BindingFlags.NonPublic | BindingFlags.Static);
        var cache = (ConditionalWeakTable<Type, FieldInfo[]>)(cacheField?.GetValue(null)
            ?? throw new InvalidOperationException("The MVC instance field cache was not found."));
        _ = FurionCacheReflection.ClearConcurrentDictionaries(pluginInstance, cache);

        var weakContext = new WeakReference(loadContext);
        loadContext.Unload();
        return weakContext;
    }

    /// <summary>
    /// 解析插件服务后移除插件并返回上下文弱引用
    /// </summary>
    /// <param name="assemblyPath">插件程序集路径</param>
    /// <param name="registry">保持存活的动态服务注册表</param>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ResolveAndRemoveDynamicService(string assemblyPath, FurionDynamicServiceRegistry registry)
    {
        var loadContext = new AssemblyLoadContext("weak-dynamic-bridge", isCollectible: true);
        var assembly = loadContext.LoadFromAssemblyPath(assemblyPath);
        var pluginType = assembly.GetType("Plugin.PluginDto", throwOnError: true)!;
        registry.Register("weak-dynamic-plugin", ServiceDescriptor.Singleton(pluginType, Activator.CreateInstance(pluginType)!));
        _ = registry.GetService(pluginType) ?? throw new InvalidOperationException("The dynamic plugin service did not resolve.");
        if (!registry.RemovePlugin("weak-dynamic-plugin"))
        {
            throw new InvalidOperationException("The dynamic plugin registration was not removed.");
        }

        var weakContext = new WeakReference(loadContext);
        loadContext.Unload();
        return weakContext;
    }

    /// <summary>
    /// 等待装载上下文被回收
    /// </summary>
    /// <param name="weakContext">装载上下文弱引用</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task AssertCollectedAsync(WeakReference weakContext, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 6 && weakContext.IsAlive; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            TestHelpers.WaitForCollection(weakContext);
        }

        await Assert.That(weakContext.IsAlive).IsFalse();
    }
}
