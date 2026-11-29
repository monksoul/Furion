// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Registry;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 共享契约程序集预装载的测试
/// </summary>
/// <remarks>
/// 清单 contracts 声明的契约程序集按安装目录找到并提前装载。
/// 装载进宿主默认的程序集装载上下文，整个进程共用同一份。
/// 宿主没有引用这些程序集时类型解析也不失败。
/// 程序集缺失时按专属错误码归因。
/// </remarks>
[ParallelLimiter<FurionHostParallelLimit>]
public sealed class FurionSharedContractPreloadTests
{
    /// <summary>
    /// 验证登记的契约程序集按安装目录预装载进默认上下文
    /// </summary>
    [Test]
    public async Task Preload_DeclaredContract_LoadsIntoDefaultContext()
    {
        const string contract = "Furion.Code.preload-probe";
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var snippets = Path.Combine(directory, "snippets");
            Directory.CreateDirectory(snippets);
            File.WriteAllText(Path.Combine(snippets, "Contract.cs"), "public interface IPreloadProbe { }");
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            FurionTestPluginCompiler.Compile(directory, "preload-probe", ["snippets/**"]);
            FurionSharedContracts.Refresh("contract-demo", [contract], directory);
            try
            {
                FurionSharedContracts.Preload("contract-demo", directory);

                var loaded = FurionSharedContracts.Resolve(contract, directory);
                await Assert.That(loaded).IsNotNull();
                await Assert.That(loaded!.GetName().Name).IsEqualTo(contract);
                await Assert.That(FurionSharedContracts.Resolve(contract, directory)).IsSameReferenceAs(loaded);
                await Assert.That(AssemblyLoadContext.Default.Assemblies).Contains(assembly => assembly.GetName().Name == contract);
            }
            finally
            {
                FurionSharedContracts.Remove("contract-demo");
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// 验证缺失的契约程序集按专属错误码拒绝
    /// </summary>
    [Test]
    public async Task Preload_MissingContract_ThrowsDedicatedCode()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            FurionSharedContracts.Refresh("contract-missing", ["Furion.Absent.Contracts"], directory);
            try
            {
                var exception = (await Assert.That(() => FurionSharedContracts.Preload("contract-missing", directory)).ThrowsExactly<FurionSharedContractException>())!;

                await Assert.That(exception.Code).IsEqualTo("plugin.contract_missing");
                await Assert.That(exception.Contract).IsEqualTo("Furion.Absent.Contracts");
                await Assert.That(exception.PluginId).IsEqualTo("contract-missing");
                await Assert.That(FurionSharedContracts.Resolve("Furion.Absent.Contracts", directory)).IsNull();
            }
            finally
            {
                FurionSharedContracts.Remove("contract-missing");
            }
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>
    /// 验证未登记契约的插件预装载零动作且未知插件的撤销零动作
    /// </summary>
    [Test]
    public void Preload_PluginWithoutContracts_IsNoOp()
    {
        FurionSharedContracts.Preload("contract-none", TestHelpers.CreateTempDirectory());
        FurionSharedContracts.Remove("contract-none");
    }

    /// <summary>
    /// 验证插件目录未命中时按登记目录定位契约程序集
    /// </summary>
    [Test]
    public async Task Resolve_RegisteredDirectory_IsProbedWhenPluginDirectoryMisses()
    {
        const string contract = "Furion.Code.preload-probe-two";
        var ownerDirectory = TestHelpers.CreateTempDirectory();
        var probeDirectory = TestHelpers.CreateTempDirectory();
        try
        {
            var snippets = Path.Combine(ownerDirectory, "snippets");
            Directory.CreateDirectory(snippets);
            File.WriteAllText(Path.Combine(snippets, "Contract.cs"), "public interface IPreloadProbeTwo { }");
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(ownerDirectory, "Furion.Abstractions.dll"));
            FurionTestPluginCompiler.Compile(ownerDirectory, "preload-probe-two", ["snippets/**"]);
            FurionSharedContracts.Refresh("contract-demo-two", [contract], ownerDirectory);
            try
            {
                var loaded = FurionSharedContracts.Resolve(contract, probeDirectory);

                await Assert.That(loaded).IsNotNull();
                await Assert.That(loaded!.GetName().Name).IsEqualTo(contract);
            }
            finally
            {
                FurionSharedContracts.Remove("contract-demo-two");
            }
        }
        finally
        {
            Directory.Delete(ownerDirectory, recursive: true);
            Directory.Delete(probeDirectory, recursive: true);
        }
    }

    /// <summary>
    /// 验证按名解析在文件缺失且目录不存在时回答空
    /// </summary>
    [Test]
    public async Task Resolve_MissingDirectory_ReturnsNull()
    {
        await Assert.That(FurionSharedContracts.Resolve("Furion.Absent.Contracts", Path.Combine(TestHelpers.CreateTempDirectory(), "missing"))).IsNull();
        await Assert.That(FurionSharedContracts.Resolve("Furion.Absent.Contracts")).IsNull();
    }

    /// <summary>
    /// 验证空名被拒绝
    /// </summary>
    [Test]
    public async Task Resolve_BlankName_Throws()
    {
        var exception = (await Assert.That(() => FurionSharedContracts.Resolve(" ", null)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("name");
        var exception2 = (await Assert.That(() => FurionSharedContracts.Preload(" ", TestHelpers.CreateTempDirectory())).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("pluginId");
    }

    /// <summary>
    /// 验证空契约登记不写入契约视图，也不干扰其他契约
    /// </summary>
    [Test]
    public async Task Refresh_EmptyContracts_DoesNotRegister()
    {
        var contract = "Furion.Code.f9-empty-" + Guid.NewGuid().ToString("N");
        FurionSharedContracts.Refresh("f9-empty-plugin", []);
        try
        {
            await Assert.That(FurionSharedContracts.Contains(contract)).IsFalse();
            FurionSharedContracts.Refresh("f9-owner", [contract]);
            for (var i = 0; i < 100; i++)
            {
                FurionSharedContracts.Refresh("f9-empty-plugin-" + i, []);
            }

            await Assert.That(FurionSharedContracts.Contains(contract)).IsTrue();
        }
        finally
        {
            FurionSharedContracts.Remove("f9-owner");
            for (var i = 0; i < 100; i++)
            {
                FurionSharedContracts.Remove("f9-empty-plugin-" + i);
            }

            FurionSharedContracts.Remove("f9-empty-plugin");
        }
    }

    /// <summary>
    /// 验证插件从有契约变为空契约时撤销原登记
    /// </summary>
    [Test]
    public async Task Refresh_ThenEmpty_RevokesContract()
    {
        var contract = "Furion.Code.f9-revoke-" + Guid.NewGuid().ToString("N");
        try
        {
            FurionSharedContracts.Refresh("f9-revoke-plugin", [contract]);
            await Assert.That(FurionSharedContracts.Contains(contract)).IsTrue();

            FurionSharedContracts.Refresh("f9-revoke-plugin", []);
            await Assert.That(FurionSharedContracts.Contains(contract)).IsFalse();
        }
        finally
        {
            FurionSharedContracts.Remove("f9-revoke-plugin");
        }
    }

    /// <summary>
    /// 验证第二个同名契约提供者被拒绝，且移除首个提供者后没有可回落提供者
    /// </summary>
    [Test]
    public async Task Remove_FirstProvider_LeavesNoFallbackProvider()
    {
        var suffix = Guid.NewGuid().ToString("N");
        var compileId = "f20fallback" + suffix;
        var contract = "Furion.Code." + compileId;
        var ownerA = TestHelpers.CreateTempDirectory();
        var ownerB = TestHelpers.CreateTempDirectory();
        var probe = TestHelpers.CreateTempDirectory();
        try
        {
            var snippets = Path.Combine(ownerA, "snippets");
            Directory.CreateDirectory(snippets);
            File.WriteAllText(Path.Combine(snippets, "Contract.cs"), "public interface IF20Fallback { }");
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(ownerA, "Furion.Abstractions.dll"));
            FurionTestPluginCompiler.Compile(ownerA, compileId, ["snippets/**"]);
            File.Copy(Path.Combine(ownerA, contract + ".dll"), Path.Combine(ownerB, contract + ".dll"));

            FurionSharedContracts.Refresh("provider-a-" + suffix, [contract], ownerA);

            var rejection = (FurionPluginPackageException?)null;
            try
            {
                FurionSharedContracts.Refresh("provider-b-" + suffix, [contract], ownerB);
            }
            catch (FurionPluginPackageException exception)
            {
                rejection = exception;
            }

            await Assert.That(rejection).IsNotNull().Because("a shared contract name has a single owner");
            await Assert.That(rejection!.Code).IsEqualTo(FurionPluginPackageException.InvalidManifestCode);
            try
            {
                FurionSharedContracts.Remove("provider-a-" + suffix);

                var loaded = FurionSharedContracts.Resolve(contract, probe);

                await Assert.That(loaded).IsNull().Because("the rejected provider was never registered");
            }
            finally
            {
                FurionSharedContracts.Remove("provider-a-" + suffix);
                FurionSharedContracts.Remove("provider-b-" + suffix);
            }
        }
        finally
        {
            Directory.Delete(ownerA, recursive: true);
            Directory.Delete(ownerB, recursive: true);
            Directory.Delete(probe, recursive: true);
        }
    }
}
