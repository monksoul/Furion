// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using ReflectionAssembly = System.Reflection.Assembly;
using System.Reflection;

namespace Furion.Tool.Tests;

/// <summary>
/// 工具库公开面的测试
/// </summary>
/// <remarks>
/// Furion.Pack 与 Furion.Diagnose 的 IsPackable 为 false，不对外发布，公开类型为 internal，
/// 两个库的内部类型经 InternalsVisibleTo 提供给命令行工具与测试工程使用。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证两个工具库不导出任何公开类型
    /// </summary>
    /// <remarks>
    /// 工具库属于命令行工具的实现细节，可访问类型由 InternalsVisibleTo 指定。
    /// 一旦某个类型以 public 暴露，公开面就会随工具包外泄，本用例即失败。
    /// </remarks>
    [Test]
    public async Task ToolLibraries_ExposeNoPublicApi()
    {
        string[] toolLibraries = ["Furion.Pack", "Furion.Diagnose"];
        foreach (var library in toolLibraries)
        {
            var assembly = ReflectionAssembly.Load(new AssemblyName(library));
            var exported = assembly.GetExportedTypes();
            await Assert.That(exported).IsEmpty()
                .Because($"{library} is an implementation detail of the command-line tool and must not export public types; leaked types: {string.Join(", ", exported.Select(static type => type.FullName))}");
        }
    }
}
