// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Registry;
using System.Collections;
using System.Runtime.CompilerServices;

namespace Furion.Tests;

/// <summary>
/// 插件里使用 C# 集合表达式时的卸载测试
/// </summary>
/// <remarks>
/// 集合表达式面向接口目标时，编译器会在当前程序集内生成包装类型。
/// 包装类型被宿主保留时会钉住装载上下文。
/// 装载使用集合表达式返回结果的插件，调用后卸载并验证装载上下文可回收。
/// </remarks>
public sealed class FurionPluginCollectionExpressionTests
{
    /// <summary>
    /// 用集合表达式返回结果的插件卸载后装载上下文可回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task PluginUsingCollectionExpression_ReclaimsLoadContext(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var installPath = Path.Combine(directory, "collection-expression");
            Directory.CreateDirectory(Path.Combine(installPath, "snippets"));
            await File.WriteAllTextAsync(
                Path.Combine(installPath, "snippets", "CollectionPlugin.cs"),
                CollectionPluginSource,
                cancellationToken);
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(installPath, "Furion.Abstractions.dll"), true);

            var weak = await LoadInvokeAndUnload(installPath);
            for (var attempt = 0; attempt < 40 && weak.IsAlive; attempt++)
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true);
                GC.WaitForPendingFinalizers();
                await Task.Delay(25, cancellationToken);
            }

            await Assert.That(weak.IsAlive).IsFalse().Because("The plugin load context that used collection expressions was not collected.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 装载插件、调用集合表达式方法并卸载装载上下文
    /// </summary>
    /// <remarks>
    /// 禁止内联。
    /// 方法返回后不留任何插件类型或实例的强引用，回收判定只看装载上下文本身。
    /// </remarks>
    /// <param name="installPath">插件安装目录</param>
    /// <returns>装载上下文弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<WeakReference> LoadInvokeAndUnload(string installPath)
    {
        var entry = FurionTestPluginCompiler.Compile(installPath, "collection-expression", ["snippets/**"]);
        var assemblyPath = Path.Combine(installPath, entry);
        var context = new FurionPluginLoadContext("collection-expression", assemblyPath);
        var weak = new WeakReference(context);
        var assembly = context.LoadFromAssemblyPath(assemblyPath);
        var type = assembly.GetType("CollectionExpressionPlugin.CollectionProbe", throwOnError: true)!;
        var method = type.GetMethod("Build", BindingFlags.Public | BindingFlags.Static)!;
        var result = method.Invoke(null, null);
        await Assert.That(result).IsNotNull();
        await Assert.That(((ICollection)result!).Count).IsEqualTo(2);

        context.Unload();
        return weak;
    }

    /// <summary>
    /// 用集合表达式返回结果的插件源码
    /// </summary>
    private const string CollectionPluginSource = """
using System.Collections.Generic;

namespace CollectionExpressionPlugin;

/// <summary>
/// 用集合表达式构造返回值的探针
/// </summary>
public static class CollectionProbe
{
    /// <summary>
    /// 用集合表达式返回只读列表
    /// </summary>
    /// <returns>两个元素</returns>
    public static IReadOnlyList<string> Build() => [.. new[] { "alpha", "beta" }];
}
""";
}
