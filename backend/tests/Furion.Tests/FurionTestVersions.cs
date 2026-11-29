// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 测试读取的版本信息
/// </summary>
/// <remarks>
/// 版本取自框架程序集的说明版本，不读仓库文件，不另写版本字面量。
/// </remarks>
internal static class FurionTestVersions
{
    /// <summary>
    /// 读取当前框架版本
    /// </summary>
    /// <returns>框架版本号</returns>
    /// <exception cref="InvalidOperationException">程序集未声明说明版本时抛出</exception>
    internal static string CurrentFrameworkVersion()
    {
        var informational = typeof(FurionApp).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var version = informational?.Split('+', 2)[0];
        return string.IsNullOrWhiteSpace(version)
            ? throw new InvalidOperationException("The Furion assembly must declare an informational version.")
            : version;
    }
}
