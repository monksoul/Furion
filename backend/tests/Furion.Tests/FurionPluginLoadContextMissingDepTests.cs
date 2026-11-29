// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 私有依赖缺失时硬失败的测试
/// </summary>
/// <remarks>
/// 私有依赖缺失时加载直接失败，不绑定宿主同名程序集。
/// </remarks>
public sealed class FurionPluginLoadContextMissingDepTests
{
    /// <summary>
    /// 未声明的未知程序集按运行时标准缺失语义处理，不升级为插件级失败
    /// </summary>
    /// <remarks>
    /// 运行时与第三方库会用 Type.GetType 做可选探测，例如 Microsoft.Data.Sqlite 探测 WinRT 投影，
    /// 探测失败必须返回标准缺失异常，不能抛出插件级异常打断插件激活。
    /// </remarks>
    [Test]
    public async Task Load_UndeclaredUnknownAssembly_FallsBackToStandardMissingException()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "entry.dll"), [1, 2, 3]);
            var context = new FurionPluginLoadContext("test-plugin", Path.Combine(directory, "entry.dll"));

            var exception = (await Assert.That(() => context.LoadFromAssemblyName(new AssemblyName("Furion.Plugin.NoSuchPrivateDep"))).ThrowsExactly<FileNotFoundException>())!;

            await Assert.That(exception).IsTypeOf<FileNotFoundException>();
            await Assert.That(WalkTo<FurionPluginOperationException>(exception)).IsNull();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// WinRT 运行时投影探测直接返回空，不当作插件缺私有依赖
    /// </summary>
    [Test]
    public async Task Load_WinRTRuntimeProbe_ReturnsNullWithoutPluginFailure()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "entry.dll"), [1, 2, 3]);
            var context = new FurionPluginLoadContext("test-plugin", Path.Combine(directory, "entry.dll"));
            var load = typeof(FurionPluginLoadContext).GetMethod("Load", BindingFlags.Instance | BindingFlags.NonPublic)!;

            var result = load.Invoke(context, [new AssemblyName("Windows") { ContentType = AssemblyContentType.WindowsRuntime }]);

            await Assert.That(result).IsNull().Because("WinRT runtime projections are optional probes, not plugin dependencies.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 默认上下文版本低于请求版本时拒绝回退
    /// </summary>
    [Test]
    public async Task Load_DefaultContextLowerVersion_ThrowsAssemblyLoadFailed()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "entry.dll"), [1, 2, 3]);
            var context = new FurionPluginLoadContext("test-plugin", Path.Combine(directory, "entry.dll"));
            var requested = new AssemblyName("Furion.Abstractions") { Version = new Version(99, 0, 0, 0) };

            var exception = (await Assert.That(() => context.LoadFromAssemblyName(requested)).ThrowsExactly<FileLoadException>())!;

            var op = WalkTo<FurionPluginOperationException>(exception);
            await Assert.That(op).IsNotNull();
            await Assert.That(op!.Code).IsEqualTo("plugin.assembly_load_failed");
            await Assert.That(op.Message).Contains("requested 99.0.0.0");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 沿异常链查找指定类型的异常
    /// </summary>
    /// <typeparam name="T">目标异常类型</typeparam>
    /// <param name="exception">起点异常</param>
    /// <returns>命中的异常，未命中为空</returns>
    private static T? WalkTo<T>(Exception exception) where T : Exception
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is T matched)
            {
                return matched;
            }
        }

        return null;
    }
}
