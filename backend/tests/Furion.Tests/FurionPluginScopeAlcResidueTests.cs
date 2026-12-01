// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Options;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 插件受限视图与可回收装载上下文残留测试
/// </summary>
/// <remarks>
/// 服务类型的泛型实参来自可回收装载上下文时，宿主回退必须拒绝。
/// 否则宿主容器会永久缓存闭合插件类型的服务，装载上下文不可回收。
/// </remarks>
[ParallelLimiter<FurionHostParallelLimit>]
public sealed class FurionPluginScopeAlcResidueTests
{
    /// <summary>
    /// 验证宿主回退不会返回闭合了插件类型的框架泛型服务
    /// </summary>
    /// <remarks>
    /// 只断言不返回服务，装载上下文是否回收由 Release 卸载残留套件验证。
    /// 反射构造闭合泛型会钉住探针上下文，本用例不做回收断言。
    /// </remarks>
    [Test]
    public async Task HostFallback_MustNotServePluginClosedGenerics()
    {
        await Assert.That(ProbeClosedGenericFallback()).IsFalse();
    }

    /// <summary>
    /// 在可回收装载上下文里登记闭合插件类型的选项服务
    /// </summary>
    /// <returns>取到服务返回真</returns>
    private static bool ProbeClosedGenericFallback()
    {
        var assemblyPath = Path.Combine(AppContext.BaseDirectory, "Furion.TestPlugin.dll");
        var context = new AssemblyLoadContext("plugin-scope-options-probe", isCollectible: true);
        var served = false;

        var assembly = context.LoadFromAssemblyPath(assemblyPath);
        var pluginType = assembly.GetTypes().First(static type => type.IsClass && type.IsPublic);
        var serviceType = typeof(IOptions<>).MakeGenericType(pluginType);
        var instance = typeof(Options)
            .GetMethod(nameof(Options.Create))!
            .MakeGenericMethod(pluginType)
            .Invoke(null, [null]);

        using (var host = new ServiceCollection().AddSingleton(serviceType, instance!).BuildServiceProvider())
        {
            var registry = new FurionDynamicServiceRegistry(host);
            var view = new FurionPluginServiceScope("demo", () => registry.GetPluginProvider("demo"), host);
            served = view.GetService(serviceType) is not null;
        }

        context.Unload();
        return served;
    }
}
