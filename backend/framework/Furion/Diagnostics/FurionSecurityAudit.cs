// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 记录插件访问被拒绝的审计信息
/// </summary>
/// <remarks>
/// 能力越权、归属或租户越权、跨插件调用验签失败等拒绝都记入安全审计。
/// </remarks>
internal static class FurionSecurityAudit
{
    /// <summary>
    /// 事件或身份归属越权
    /// </summary>
    public const string AttributionDeniedReason = "attribution";

    /// <summary>
    /// 租户作用域越权
    /// </summary>
    public const string TenantDeniedReason = "tenant";

    /// <summary>
    /// 读取含机密键的运行时配置
    /// </summary>
    public const string ConfigurationInspectAction = "configuration.inspect";

    /// <summary>
    /// 审计文本最长字符数
    /// </summary>
    private const int MaxDetailLength = 512;

    /// <summary>
    /// 记录一次插件访问被拒绝
    /// </summary>
    /// <param name="reason">受控拒绝原因短码</param>
    /// <param name="pluginId">发起方插件标识，匿名请求为空</param>
    /// <param name="detail">目标或请求上下文细节，默认空</param>
    /// <param name="logger">日志记录器，为空时仅计数，默认空</param>
    public static void Denied(string reason, string? pluginId, string? detail = null, ILogger? logger = null)
    {
        FurionMetrics.SecurityDenied.Add(1, new KeyValuePair<string, object?>("reason", reason));
        logger?.LogWarning("Plugin access denied (reason={Reason}, plugin={PluginId}{Detail})",
            reason, string.IsNullOrEmpty(pluginId) ? "(anonymous)" : Sanitize(pluginId),
            string.IsNullOrEmpty(detail) ? string.Empty : ", " + Sanitize(detail));
    }

    /// <summary>
    /// 清洗审计文本里的控制字符并限长
    /// </summary>
    /// <remarks>
    /// 客户端可控文本写进日志前必须经本方法。
    /// 否则换行等控制字符会伪造审计行。
    /// </remarks>
    /// <param name="value">原始文本</param>
    /// <returns>去掉控制字符并截断后的文本</returns>
    internal static string Sanitize(string value)
    {
        var builder = new StringBuilder(Math.Min(value.Length, MaxDetailLength));
        foreach (var character in value)
        {
            if (builder.Length == MaxDetailLength)
            {
                break;
            }

            if (!char.IsControl(character))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }
}
