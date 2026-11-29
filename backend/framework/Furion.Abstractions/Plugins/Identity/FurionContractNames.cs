// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.RegularExpressions;

namespace Furion.Plugins.Identity;

/// <summary>
/// 契约程序集简单名规则
/// </summary>
/// <remarks>
/// 简单名指不带路径和扩展名的程序集名称。
/// </remarks>
internal static partial class FurionContractNames
{
    /// <summary>
    /// 校验契约程序集简单名是否合法
    /// </summary>
    /// <remarks>
    /// 合法名称以字母开头，只含字母、数字和下划线。
    /// 段间用点分隔，每段也以字母开头。
    /// </remarks>
    /// <param name="assemblyName">待校验的程序集简单名，可为空</param>
    /// <returns>合法返回真</returns>
    internal static bool IsValid(string? assemblyName) => assemblyName is not null && NameRegex().IsMatch(assemblyName);

    /// <summary>
    /// 契约程序集简单名校验正则
    /// </summary>
    /// <returns>正则对象</returns>
    [GeneratedRegex("^[A-Za-z][A-Za-z0-9_]*([.][A-Za-z][A-Za-z0-9_]*)*$", RegexOptions.CultureInvariant)]
    private static partial Regex NameRegex();
}
