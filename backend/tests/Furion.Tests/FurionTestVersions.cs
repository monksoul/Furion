// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 供测试读取的框架版本信息
/// </summary>
/// <remarks>
/// 版本取自 Furion 程序集的信息版本，去掉加号后的构建元数据。
/// 测试不要另写版本字面量。
/// </remarks>
internal static class FurionTestVersions
{
    /// <summary>
    /// 读取当前框架版本
    /// </summary>
    /// <returns>框架版本，不含构建元数据</returns>
    /// <exception cref="InvalidOperationException">程序集未声明信息版本或值为空时抛出</exception>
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
