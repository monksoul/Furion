// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.RegularExpressions;

namespace Furion.Tests;

/// <summary>
/// 错误码契约测试
/// </summary>
/// <remarks>
/// 错误码按域收在单一常量类，跨域的取值不得重复。
/// 所有取值必须符合小写蛇形分段格式。
/// </remarks>
public sealed partial class FurionErrorCodeContractTests
{
    /// <summary>
    /// 验证平台、认证与请求域错误码唯一且格式合法
    /// </summary>
    [Test]
    public async Task ErrorCodes_AreUniqueAndWellFormed()
    {
        var codes = new List<(string Source, string Name, string Value)>();
        Collect(codes, typeof(FurionDefaults), "FurionDefaults", onlyCodeSuffix: true);
        Collect(codes, typeof(FurionException).Assembly.GetType("Furion.Web.Authentication.FurionAuthenticationErrorCodes"), "Authentication", onlyCodeSuffix: false);
        Collect(codes, typeof(FurionException).Assembly.GetType("Furion.Web.Pipeline.FurionRequestErrorCodes"), "Request", onlyCodeSuffix: false);

        await Assert.That(codes).IsNotEmpty();
        foreach (var (source, name, value) in codes)
        {
            await Assert.That(ErrorCodeSyntax().IsMatch(value)).IsTrue().Because($"{source}.{name} has invalid error code '{value}'.");
        }

        var duplicates = codes
            .GroupBy(entry => entry.Value, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key + " -> " + string.Join(", ", group.Select(entry => entry.Source + "." + entry.Name)))
            .ToArray();
        await Assert.That(duplicates).IsEmpty();
    }

    /// <summary>
    /// 从一个常量类型收集错误码字段
    /// </summary>
    /// <param name="codes">收集目标</param>
    /// <param name="type">常量类型，为空时忽略</param>
    /// <param name="source">来源名称</param>
    /// <param name="onlyCodeSuffix">是否只收集名称以 <c>Code</c> 结尾的字段</param>
    private static void Collect(List<(string Source, string Name, string Value)> codes, Type? type, string source, bool onlyCodeSuffix)
    {
        if (type is null)
        {
            return;
        }

        foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
        {
            if (onlyCodeSuffix && !field.Name.EndsWith("Code", StringComparison.Ordinal))
            {
                continue;
            }

            if (field.IsLiteral && field.FieldType == typeof(string) && field.GetRawConstantValue() is string value && value.Contains('.', StringComparison.Ordinal))
            {
                codes.Add((source, field.Name, value));
            }
        }
    }

    /// <summary>
    /// 小写蛇形分段错误码语法
    /// </summary>
    /// <returns>错误码格式正则</returns>
    [GeneratedRegex("^[a-z][a-z0-9_]*(\\.[a-z][a-z0-9_]*)*$", RegexOptions.CultureInvariant)]
    private static partial Regex ErrorCodeSyntax();
}
