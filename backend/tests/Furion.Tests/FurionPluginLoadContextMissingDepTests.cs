// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Registry;
using System.Collections.Frozen;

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
    /// 验证未声明程序集退回标准缺失异常
    /// </summary>
    /// <remarks>
    /// 运行时与第三方库用 <c>Type.GetType</c> 做可选探测。
    /// 探测失败必须返回标准缺失异常，不能抛出插件级异常。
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
    /// 验证 WinRT 运行时投影探测返回空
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
    /// 验证默认上下文版本不足时拒绝回退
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
    /// 验证 <c>runtimeTargets</c> 条目计入私有程序集
    /// </summary>
    [Test]
    public async Task ReadPrivateAssemblyNames_RuntimeTargetOnlyAssembly_Included()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var entry = Path.Combine(directory, "entry.dll");
            File.WriteAllBytes(entry, [1, 2, 3]);
            var rid = RuntimeInformation.RuntimeIdentifier;
            var deps = $$"""
                {
                  "targets": {
                    "net11.0": {
                      "Entry/1.0.0": {
                        "runtimeTargets": {
                          "runtimes/{{rid}}/lib/net11.0/Furion.MissingPrivateDep.dll": {
                            "rid": "{{rid}}",
                            "assetType": "runtime"
                          }
                        }
                      }
                    }
                  }
                }
                """;
            File.WriteAllText(Path.ChangeExtension(entry, ".deps.json"), deps);
            var method = typeof(FurionPluginLoadContext).GetMethod("ReadPrivateAssemblyNames",
                BindingFlags.Static | BindingFlags.NonPublic)!;
            var names = (FrozenSet<string>)method.Invoke(null, [entry])!;

            await Assert.That(names.Contains("Furion.MissingPrivateDep")).IsTrue();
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
