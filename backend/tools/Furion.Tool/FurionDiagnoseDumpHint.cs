// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tool;

/// <summary>
/// 诊断转储保留提示
/// </summary>
/// <remarks>
/// 保留的转储可能含凭据、令牌等敏感内容。
/// 提供可粘贴的清理命令，由用户决定何时删除。
/// </remarks>
internal static class FurionDiagnoseDumpHint
{
    /// <summary>
    /// 敏感内容警告
    /// </summary>
    internal const string CredentialWarning =
        "The retained dump may contain credentials, tokens or other secrets copied from the process heap; keep it private and delete it after inspection.";

    /// <summary>
    /// 生成可粘贴的清理命令
    /// </summary>
    /// <remarks>
    /// Windows 返回 PowerShell 命令，其他平台返回 <c>rm</c> 命令。
    /// </remarks>
    /// <param name="dumpPath">转储文件路径</param>
    /// <returns>按当前平台生成的删除命令</returns>
    internal static string BuildCleanupCommand(string dumpPath) => OperatingSystem.IsWindows()
        ? "Remove-Item -LiteralPath '" + dumpPath + "' -Force"
        : "rm -f -- '" + dumpPath + "'";
}
