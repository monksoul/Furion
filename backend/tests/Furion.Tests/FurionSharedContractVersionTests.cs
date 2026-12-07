// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 共享契约换版检测测试
/// </summary>
/// <remarks>
/// 默认上下文已经装载同名契约时，磁盘换成另一个版本必须拒绝再次激活。
/// </remarks>
public sealed class FurionSharedContractVersionTests
{
    /// <summary>
    /// 验证默认上下文已装载旧版本时拒绝新版本
    /// </summary>
    [Test]
    public async Task Preload_DefaultContextHasDifferentVersion_ThrowsChanged()
    {
        var currentDirectory = TestHelpers.CreateTempDirectory();
        var nextDirectory = TestHelpers.CreateTempDirectory();
        const string pluginId = "shared-contract-version";
        try
        {
            var currentPath = await CompileContract(currentDirectory, "1.0.0.0");
            _ = await CompileContract(nextDirectory, "2.0.0.0");
            _ = AssemblyLoadContext.Default.LoadFromAssemblyPath(currentPath);
            FurionSharedContracts.Refresh(pluginId, ["Demo.Contracts"], nextDirectory);

            var exception = (await Assert.That(() => FurionSharedContracts.Preload(pluginId, nextDirectory)).ThrowsExactly<FurionSharedContractException>())!;

            await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginContractIncompatibleCode);
        }
        finally
        {
            FurionSharedContracts.Remove(pluginId);
            TestHelpers.TryDeleteDirectory(currentDirectory);
            TestHelpers.TryDeleteDirectory(nextDirectory);
        }
    }

    /// <summary>
    /// 编译指定版本的同名契约程序集
    /// </summary>
    /// <param name="directory">输出目录</param>
    /// <param name="version">程序集版本</param>
    /// <returns>程序集路径</returns>
    private static async Task<string> CompileContract(string directory, string version)
    {
        var source = CSharpSyntaxTree.ParseText(
            $"[assembly: System.Reflection.AssemblyVersion(\"{version}\")]\npublic sealed class Contract {{ }}",
            CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest),
            "Contract.cs");
        var references = new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) };
        var compilation = CSharpCompilation.Create(
            "Demo.Contracts",
            [source],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var path = Path.Combine(directory, "Demo.Contracts.dll");
        using var stream = File.Create(path);
        var result = compilation.Emit(stream);
        await Assert.That(result.Success).IsTrue();
        return path;
    }
}
