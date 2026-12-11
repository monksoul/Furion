// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tool.Tests;

/// <summary>
/// 命令行测试的路径与构建配置辅助方法
/// </summary>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 定位 backend 目录
    /// </summary>
    /// <returns>backend 目录</returns>
    /// <exception cref="InvalidOperationException">从测试输出目录向上找不到 Furion.sln 时抛出</exception>
    private static string FindBackendRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Furion.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("The backend root could not be located from the test output directory.");
    }

    /// <summary>
    /// 解析当前测试程序集的构建配置与目标框架
    /// </summary>
    /// <remarks>
    /// 测试输出目录形如 bin/{配置}/{目标框架}，据此定位同配置的兄弟工程产物。
    /// </remarks>
    /// <returns>构建配置与目标框架</returns>
    /// <exception cref="InvalidOperationException">输出目录缺少配置层级时抛出</exception>
    private static (string Configuration, string TargetFramework) ResolveBuildFlavor()
    {
        var targetFramework = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
        var configuration = targetFramework.Parent;
        if (configuration is null)
        {
            throw new InvalidOperationException($"The build configuration could not be derived from '{AppContext.BaseDirectory}'.");
        }

        return (configuration.Name, targetFramework.Name);
    }
}
