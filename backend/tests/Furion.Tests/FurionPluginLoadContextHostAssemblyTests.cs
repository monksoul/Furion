// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Registry;
using System.Reflection.Emit;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 宿主提供程序集的装载解析测试
/// </summary>
/// <remarks>
/// 清单声明的宿主程序集按默认上下文解析。
/// 宿主缺失时按插件程序集装载失败拒绝。
/// </remarks>
public sealed class FurionPluginLoadContextHostAssemblyTests
{
    /// <summary>
    /// 验证声明的宿主程序集优先从默认上下文解析
    /// </summary>
    [Test]
    public async Task Load_DeclaredHostAssembly_SharesDefaultContextOverDepsJsonPrivateDependency()
    {
        var directory = TestHelpers.CreateTempDirectory();
        var context = default(FurionPluginLoadContext);
        try
        {
            var entry = Path.Combine(directory, "demo.dll");
            File.WriteAllBytes(entry, [1, 2, 3]);
            File.WriteAllText(Path.ChangeExtension(entry, ".deps.json"), """
                {
                  "targets": {
                    "net11.0": {
                      "Furion.Tests/1.0.0": { "runtime": { "lib/net11.0/Furion.Tests.dll": {} } }
                    }
                  }
                }
                """);
            context = new FurionPluginLoadContext("host-shared", entry, hostAssemblies: ["Furion.Tests.dll"]);

            var assembly = context.LoadFromAssemblyName(new AssemblyName("Furion.Tests"));

            await Assert.That(assembly).IsSameReferenceAs(typeof(FurionPluginLoadContextHostAssemblyTests).Assembly);
        }
        finally
        {
            context?.Unload();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证声明的宿主程序集优先于插件目录自带副本
    /// </summary>
    [Test]
    public async Task Load_DeclaredHostAssembly_PreferredOverBundledCopy()
    {
        var directory = TestHelpers.CreateTempDirectory();
        FurionPluginLoadContext? context = null;
        try
        {
            var name = "Furion.HostSharedProbe" + Guid.NewGuid().ToString("N");
            var hostAssembly = AssemblyLoadContext.Default.LoadFromStream(new MemoryStream(CreateLibrary(new Version(15, 0, 0, 0), name)));
            File.WriteAllBytes(Path.Combine(directory, name + ".dll"), CreateLibrary(new Version(13, 0, 0, 0), name));
            var entry = Path.Combine(directory, "demo.dll");
            File.WriteAllBytes(entry, [1, 2, 3]);
            context = new FurionPluginLoadContext("host-shared", entry, hostAssemblies: [name]);

            var assembly = context.LoadFromAssemblyName(new AssemblyName(name));

            await Assert.That(assembly).IsSameReferenceAs(hostAssembly);
            await Assert.That(assembly.GetName().Version).IsEqualTo(new Version(15, 0, 0, 0));
        }
        finally
        {
            context?.Unload();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证宿主缺少声明的程序集时抛出装载失败
    /// </summary>
    [Test]
    public async Task Load_DeclaredHostAssemblyMissingInHost_ThrowsAssemblyLoadFailed()
    {
        var directory = TestHelpers.CreateTempDirectory();
        var context = default(FurionPluginLoadContext);
        try
        {
            var entry = Path.Combine(directory, "demo.dll");
            File.WriteAllBytes(entry, [1, 2, 3]);
            context = new FurionPluginLoadContext("host-shared", entry, hostAssemblies: ["Furion.Plugin.MissingHostAssembly"]);

            var exception = (await Assert.That(() => context.LoadFromAssemblyName(new AssemblyName("Furion.Plugin.MissingHostAssembly"))).ThrowsExactly<FileLoadException>())!;

            var operation = FindOperationException(exception);
            await Assert.That(operation).IsNotNull();
            await Assert.That(operation!.Code).IsEqualTo("plugin.assembly_load_failed");
            await Assert.That(operation.Message).Contains("Furion.Plugin.MissingHostAssembly");
            await Assert.That(operation.Message).Contains("host-shared");
        }
        finally
        {
            context?.Unload();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 沿异常链查找插件操作异常
    /// </summary>
    /// <param name="exception">起点异常</param>
    /// <returns>命中的异常，未命中为空</returns>
    private static FurionPluginOperationException? FindOperationException(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is FurionPluginOperationException operation)
            {
                return operation;
            }
        }

        return null;
    }

    /// <summary>
    /// 创建同名测试程序集
    /// </summary>
    /// <param name="version">程序集版本</param>
    /// <param name="name">程序集名</param>
    /// <returns>程序集字节</returns>
    private static byte[] CreateLibrary(Version version, string name)
    {
        var builder = new PersistedAssemblyBuilder(new AssemblyName(name) { Version = version }, typeof(object).Assembly);
        var module = builder.DefineDynamicModule(name);
        module.DefineType(name + ".Marker", TypeAttributes.Public | TypeAttributes.Class).CreateType();
        using var stream = new MemoryStream();
        builder.Save(stream);
        return stream.ToArray();
    }
}
