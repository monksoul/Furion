// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Identity;

/// <summary>
/// 权限码与错误码的插件限定入口
/// </summary>
/// <remarks>
/// 短码指不带插件前缀的业务编码。
/// 插件异常与权限只写短码，大脑按归属插件标识限定完整码。
/// 短码已带插件前缀时不重复限定。
/// </remarks>
public static class FurionPluginCodeQualifier
{
    /// <summary>
    /// 完整码的插件限定
    /// </summary>
    /// <remarks>
    /// 归属插件标识为空或空白时直接返回原文。
    /// 短码已带这个插件前缀时不重复拼接。
    /// </remarks>
    /// <param name="pluginId">归属插件标识，为空或空白表示大脑自身短码</param>
    /// <param name="code">业务短码或完整码</param>
    /// <returns>完整码</returns>
    /// <exception cref="ArgumentNullException">短码为 null 时抛出</exception>
    /// <exception cref="ArgumentException">短码为空或只含空白，或插件标识不合法时抛出</exception>
    public static string Qualify(string? pluginId, string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        if (string.IsNullOrWhiteSpace(pluginId))
        {
            return code;
        }

        if (!FurionPluginIds.IsValid(pluginId))
        {
            throw new ArgumentException("The plugin identifier is not a valid plugin id.", nameof(pluginId));
        }

        var prefix = pluginId + ".";
        return code.StartsWith(prefix, StringComparison.Ordinal) ? code : prefix + code;
    }
}
