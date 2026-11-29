// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tool;

/// <summary>
/// 命令行参数预处理
/// </summary>
/// <remarks>
/// 双横线之后的参数原样保留。
/// </remarks>
internal static class CliArguments
{
    /// <summary>
    /// 把 <c>--name=value</c> 展开为 <c>--name</c> 与 <c>value</c>
    /// </summary>
    /// <remarks>
    /// 只处理以双横线开头且等号前有名称的参数。
    /// 双横线终止符之后的参数不再展开。
    /// </remarks>
    /// <param name="args">原始参数</param>
    /// <returns>展开后的参数</returns>
    public static string[] ExpandEqualsForm(string[] args)
    {
        var expanded = new List<string>(args.Length);
        var literal = false;
        foreach (var argument in args)
        {
            if (literal)
            {
                expanded.Add(argument);
                continue;
            }

            if (argument == "--")
            {
                literal = true;
                expanded.Add(argument);
                continue;
            }

            if (argument.StartsWith("--", StringComparison.Ordinal))
            {
                var separator = argument.IndexOf('=');
                if (separator > 2)
                {
                    expanded.Add(argument[..separator]);
                    expanded.Add(argument[(separator + 1)..]);
                    continue;
                }
            }

            expanded.Add(argument);
        }

        return [.. expanded];
    }
}
