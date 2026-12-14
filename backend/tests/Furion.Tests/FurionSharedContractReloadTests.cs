// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Furion.Tests;

/// <summary>
/// 同一共享契约重复预装载的测试
/// </summary>
/// <remarks>
/// 文件没变时再次预装载必须放行。
/// </remarks>
public sealed class FurionSharedContractReloadTests
{
    /// <summary>
    /// 验证解析之后再预装载同一契约不按换版拒绝
    /// </summary>
    [Test]
    public async Task Preload_AfterResolve_WithSameContractFile_DoesNotThrow()
    {
        var directory = TestHelpers.CreateTempDirectory();
        const string pluginId = "shared-contract-reload";
        const string contract = "Demo.Reload.Contracts";
        try
        {
            _ = CompileContract(directory, contract);
            FurionSharedContracts.Refresh(pluginId, [contract], directory);

            FurionSharedContracts.Preload(pluginId, directory);
            var loaded = FurionSharedContracts.Resolve(contract, directory);
            await Assert.That(loaded).IsNotNull();

            FurionSharedContracts.Preload(pluginId, directory);
        }
        finally
        {
            FurionSharedContracts.Remove(pluginId);
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 编译一个测试用契约程序集
    /// </summary>
    /// <param name="directory">输出目录</param>
    /// <param name="name">程序集名</param>
    /// <returns>程序集文件路径</returns>
    /// <exception cref="InvalidOperationException">契约编译失败时抛出</exception>
    private static string CompileContract(string directory, string name)
    {
        var source = CSharpSyntaxTree.ParseText(
            "public sealed class Contract { }",
            CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest),
            "Contract.cs");
        var references = new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) };
        var compilation = CSharpCompilation.Create(
            name,
            [source],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var path = Path.Combine(directory, name + ".dll");
        using var stream = File.Create(path);
        var result = compilation.Emit(stream);
        if (!result.Success)
        {
            throw new InvalidOperationException("Contract compilation failed.");
        }

        return path;
    }
}
