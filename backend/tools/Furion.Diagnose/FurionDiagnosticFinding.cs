// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnose;

/// <summary>
/// 诊断发现的严重级别
/// </summary>
internal enum FurionDiagnosticSeverity
{
    /// <summary>
    /// 仅供知悉
    /// </summary>
    Info = 0,

    /// <summary>
    /// 需要安排处理的问题
    /// </summary>
    Warning = 1,

    /// <summary>
    /// 影响可用性、留下残留或无法定论
    /// </summary>
    Error = 2
}

/// <summary>
/// 一条结构化诊断发现
/// </summary>
/// <param name="Code">稳定英文码值，CI 可判定</param>
/// <param name="Severity">严重级别</param>
/// <param name="Target">发现指向的目标，通常是插件标识</param>
/// <param name="Message">发生了什么</param>
/// <param name="Remediation">下一步怎么处理</param>
internal sealed record FurionDiagnosticFinding(
    string Code,
    FurionDiagnosticSeverity Severity,
    string Target,
    string Message,
    string Remediation);
