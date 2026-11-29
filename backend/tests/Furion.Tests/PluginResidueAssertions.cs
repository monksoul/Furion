// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 插件卸载残留断言的共享工具类
/// </summary>
/// <remarks>
/// 提供各卸载用例共用的弱引用捕获与限时回收等待。
/// 弱引用指不阻止对象被回收的引用。
/// 装载上下文指卸载插件时整体释放内存的程序集容器。
/// 回收等待总上限 30 秒，退避间隔从 100 毫秒增到 1 秒，超时即断言失败。
/// </remarks>
internal static class PluginResidueAssertions
{
    /// <summary>
    /// 断言插件已装载并创建装载上下文弱引用
    /// </summary>
    /// <param name="host">运行宿主</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>装载上下文弱引用</returns>
    /// <exception cref="ArgumentNullException">host 或 pluginId 为 null 时抛出</exception>
    /// <exception cref="ArgumentException">pluginId 为空或只含空白时抛出</exception>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static WeakReference CaptureLoadContext(FurionPluginRuntimeHost host, string pluginId)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        Assert.NotNull(host.GetAssembly(pluginId));
        Assert.NotNull(host.GetPlugin(pluginId));
        var context = AssemblyLoadContext.GetLoadContext(host.GetAssembly(pluginId)!)!;
        Fail.Unless(context.IsCollectible, "Plugin assemblies must be loaded into a collectible load context.");
        return new WeakReference(context);
    }

    /// <summary>
    /// 等待后台回收完成
    /// </summary>
    /// <remarks>
    /// 卸载与禁用只登记后台回收，断言残留、待重启或待清理前后需先等同一插件的回收结束。
    /// </remarks>
    /// <param name="registry">插件注册中心</param>
    /// <param name="pluginId">插件标识，空表示全部</param>
    /// <param name="cancellationToken">取消令牌</param>
    internal static Task DrainReclamationsAsync(this IFurionPluginRegistry registry, string? pluginId = null, CancellationToken cancellationToken = default)
        => registry is FurionPluginRegistry concrete ? concrete.DrainReclamationsAsync(pluginId, cancellationToken) : Task.CompletedTask;

    /// <summary>
    /// 等装载上下文在限定时间内被回收
    /// </summary>
    /// <param name="loadContext">装载上下文弱引用</param>
    /// <param name="scenario">回收失败时的场景描述</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">loadContext 或 scenario 为 null 时抛出</exception>
    /// <exception cref="ArgumentException">scenario 为空或只含空白时抛出</exception>
    internal static async Task AssertCollectedAsync(WeakReference loadContext, string scenario, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(loadContext);
        ArgumentException.ThrowIfNullOrWhiteSpace(scenario);
        var deadline = Environment.TickCount64 + (long)TimeSpan.FromSeconds(30).TotalMilliseconds;
        var delay = 100;
        while (loadContext.IsAlive && Environment.TickCount64 < deadline)
        {
            TestHelpers.ForceFullCollection();
            if (!loadContext.IsAlive)
            {
                break;
            }

            await Task.Delay(delay, cancellationToken);
            delay = Math.Min(delay * 2, 1000);
        }

        Fail.When(loadContext.IsAlive, scenario);
    }
}
