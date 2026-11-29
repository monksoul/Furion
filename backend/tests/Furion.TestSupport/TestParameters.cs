// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Globalization;

namespace Furion.TestSupport;

/// <summary>
/// 测试运行参数
/// </summary>
/// <remarks>
/// 运行期通过 --test-parameter 键=值 传入，优先于历史环境变量。
/// 环境变量只作为回退，保证旧脚本与本地习惯仍能工作。
/// 都未提供时由调用方给默认值。
/// </remarks>
public static class TestParameters
{
    /// <summary>
    /// 读取字符串参数
    /// </summary>
    /// <param name="name">参数名</param>
    /// <param name="environmentVariable">回退用的环境变量名</param>
    /// <returns>参数值，未提供时返回空</returns>
    public static string? GetString(string name, string environmentVariable)
    {
        if (TestContext.Parameters.TryGetValue(name, out var values) && values.Count > 0)
        {
            return values[^1];
        }

        return Environment.GetEnvironmentVariable(environmentVariable);
    }

    /// <summary>
    /// 读取正整数参数
    /// </summary>
    /// <param name="name">参数名</param>
    /// <param name="environmentVariable">回退用的环境变量名</param>
    /// <returns>正整数，未提供或非法时返回空</returns>
    public static int? GetPositiveInt(string name, string environmentVariable)
    {
        var raw = GetString(name, environmentVariable);
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > 0 ? value : null;
    }

    /// <summary>
    /// 读取布尔参数
    /// </summary>
    /// <param name="name">参数名</param>
    /// <param name="environmentVariable">回退用的环境变量名</param>
    /// <param name="defaultValue">都未提供时的默认值</param>
    /// <returns>布尔参数值</returns>
    public static bool GetBoolean(string name, string environmentVariable, bool defaultValue)
    {
        var raw = GetString(name, environmentVariable);
        if (string.IsNullOrWhiteSpace(raw))
        {
            return defaultValue;
        }

        return !(raw == "0" || raw.Equals("false", StringComparison.OrdinalIgnoreCase) || raw.Equals("no", StringComparison.OrdinalIgnoreCase));
    }
}
