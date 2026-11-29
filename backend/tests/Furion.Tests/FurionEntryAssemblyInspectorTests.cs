// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

extern alias FurionPack;
using FurionPack::Furion.Pack;

namespace Furion.Tests;

/// <summary>
/// 入口程序集静态校验测试
/// </summary>
/// <remarks>
/// 覆盖契约接口经同程序集派生接口间接实现的入口类型。
/// 校验器是打包工具内部类型，测试经反射调用。
/// </remarks>
public sealed class FurionEntryAssemblyInspectorTests
{
    /// <summary>
    /// 验证派生接口实现的入口类型被识别
    /// </summary>
    [Test]
    public async Task Inspect_PluginInterfaceDerivedInSameAssembly_RecognizesEntry()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, "plugin.cs"), """
                public interface IMyPlugin : Furion.Plugins.Registry.IFurionPlugin;

                public sealed class DerivedPlugin : IMyPlugin
                {
                    public System.Threading.Tasks.Task StartAsync(Furion.Plugins.Scope.IFurionPluginContext context, System.Threading.CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.CompletedTask;

                    public System.Threading.Tasks.Task StopAsync(Furion.Plugins.Scope.IFurionPluginContext context, System.Threading.CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.CompletedTask;
                }
                """);

            var entry = FurionTestPluginCompiler.Compile(directory, "derived-plugin", ["plugin.cs"]);
            var inspector = typeof(FurionPackException).Assembly.GetType("Furion.Pack.FurionEntryAssemblyInspector", throwOnError: true)!;
            var inspect = inspector.GetMethod("Inspect", BindingFlags.Public | BindingFlags.Static)!;
            var inspection = inspect.Invoke(null, [Path.Combine(directory, entry)])!;
            var types = ((IEnumerable<object>)inspection.GetType().GetProperty("PluginTypes")!.GetValue(inspection)!).ToList();

            var plugin = (await Assert.That(types).HasSingleItem())!;
            await Assert.That((string)plugin.GetType().GetProperty("FullName")!.GetValue(plugin)!).IsEqualTo("DerivedPlugin");
            await Assert.That((bool)plugin.GetType().GetProperty("HasPublicParameterlessConstructor")!.GetValue(plugin)!).IsTrue();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证同程序集泛型基类实现的入口类型被识别
    /// </summary>
    [Test]
    public async Task Inspect_GenericBaseClassInSameAssembly_RecognizesEntry()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, "plugin.cs"), """
                public abstract class PluginBase<T> : Furion.Plugins.Registry.IFurionPlugin
                {
                    public System.Threading.Tasks.Task StartAsync(Furion.Plugins.Scope.IFurionPluginContext context, System.Threading.CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.CompletedTask;

                    public System.Threading.Tasks.Task StopAsync(Furion.Plugins.Scope.IFurionPluginContext context, System.Threading.CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.CompletedTask;
                }

                public sealed class DerivedPlugin : PluginBase<string>;
                """);

            var entry = FurionTestPluginCompiler.Compile(directory, "generic-derived-plugin", ["plugin.cs"]);
            var inspector = typeof(FurionPackException).Assembly.GetType("Furion.Pack.FurionEntryAssemblyInspector", throwOnError: true)!;
            var inspect = inspector.GetMethod("Inspect", BindingFlags.Public | BindingFlags.Static)!;
            var inspection = inspect.Invoke(null, [Path.Combine(directory, entry)])!;
            var types = ((IEnumerable<object>)inspection.GetType().GetProperty("PluginTypes")!.GetValue(inspection)!).ToList();

            var plugin = (await Assert.That(types).HasSingleItem())!;
            await Assert.That((string)plugin.GetType().GetProperty("FullName")!.GetValue(plugin)!).IsEqualTo("DerivedPlugin");
            await Assert.That((bool)plugin.GetType().GetProperty("HasPublicParameterlessConstructor")!.GetValue(plugin)!).IsTrue();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证跨程序集契约接口实现的入口类型被识别
    /// </summary>
    [Test]
    public async Task Inspect_InterfaceInReferencedAssembly_RecognizesEntry()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, "contracts.cs"), """
                public interface IExternalPlugin : Furion.Plugins.Registry.IFurionPlugin;
                """);
            _ = FurionTestPluginCompiler.Compile(directory, "external-contracts", ["contracts.cs"]);

            File.WriteAllText(Path.Combine(directory, "plugin.cs"), """
                public sealed class DerivedPlugin : IExternalPlugin
                {
                    public System.Threading.Tasks.Task StartAsync(Furion.Plugins.Scope.IFurionPluginContext context, System.Threading.CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.CompletedTask;

                    public System.Threading.Tasks.Task StopAsync(Furion.Plugins.Scope.IFurionPluginContext context, System.Threading.CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.CompletedTask;
                }
                """);
            var entry = FurionTestPluginCompiler.Compile(directory, "external-interface-plugin", ["plugin.cs"]);
            var inspector = typeof(FurionPackException).Assembly.GetType("Furion.Pack.FurionEntryAssemblyInspector", throwOnError: true)!;
            var inspect = inspector.GetMethod("Inspect", BindingFlags.Public | BindingFlags.Static)!;
            var inspection = inspect.Invoke(null, [Path.Combine(directory, entry)])!;
            var types = ((IEnumerable<object>)inspection.GetType().GetProperty("PluginTypes")!.GetValue(inspection)!).ToList();

            var plugin = (await Assert.That(types).HasSingleItem())!;
            await Assert.That((string)plugin.GetType().GetProperty("FullName")!.GetValue(plugin)!).IsEqualTo("DerivedPlugin");
            await Assert.That((bool)plugin.GetType().GetProperty("HasPublicParameterlessConstructor")!.GetValue(plugin)!).IsTrue();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证跨程序集基类实现的入口类型被识别
    /// </summary>
    [Test]
    public async Task Inspect_BaseClassInReferencedAssembly_RecognizesEntry()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, "base.cs"), """
                public abstract class ExternalPluginBase : Furion.Plugins.Registry.IFurionPlugin
                {
                    public System.Threading.Tasks.Task StartAsync(Furion.Plugins.Scope.IFurionPluginContext context, System.Threading.CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.CompletedTask;

                    public System.Threading.Tasks.Task StopAsync(Furion.Plugins.Scope.IFurionPluginContext context, System.Threading.CancellationToken cancellationToken = default) => System.Threading.Tasks.Task.CompletedTask;
                }
                """);
            _ = FurionTestPluginCompiler.Compile(directory, "external-base", ["base.cs"]);

            File.WriteAllText(Path.Combine(directory, "plugin.cs"), """
                public sealed class DerivedPlugin : ExternalPluginBase;
                """);
            var entry = FurionTestPluginCompiler.Compile(directory, "external-plugin", ["plugin.cs"]);
            var inspector = typeof(FurionPackException).Assembly.GetType("Furion.Pack.FurionEntryAssemblyInspector", throwOnError: true)!;
            var inspect = inspector.GetMethod("Inspect", BindingFlags.Public | BindingFlags.Static)!;
            var inspection = inspect.Invoke(null, [Path.Combine(directory, entry)])!;
            var types = ((IEnumerable<object>)inspection.GetType().GetProperty("PluginTypes")!.GetValue(inspection)!).ToList();

            var plugin = (await Assert.That(types).HasSingleItem())!;
            await Assert.That((string)plugin.GetType().GetProperty("FullName")!.GetValue(plugin)!).IsEqualTo("DerivedPlugin");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }
}
