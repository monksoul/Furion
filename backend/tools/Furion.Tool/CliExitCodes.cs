// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tool;

/// <summary>
/// furion 命令行统一退出码注册表
/// </summary>
/// <remarks>
/// CI 脚本按退出码判定成败，新增命令必须使用本表的退出码，不允许私造新退出码。
/// </remarks>
internal static class CliExitCodes
{
    /// <summary>
    /// 成功
    /// </summary>
    public const int Success = 0;

    /// <summary>
    /// 工具自身内部错误、环境或采集失败
    /// </summary>
    public const int InternalError = 1;

    /// <summary>
    /// 用法错误或命令行参数校验失败
    /// </summary>
    public const int UsageError = 2;

    /// <summary>
    /// 打包校验失败
    /// </summary>
    public const int PackValidationError = 3;

    /// <summary>
    /// 签名或作者信任材料错误
    /// </summary>
    public const int SignatureTrustError = 4;

    /// <summary>
    /// 文件或网络 IO 错误
    /// </summary>
    public const int IOError = 5;

    /// <summary>
    /// 诊断发现需要处理的问题
    /// </summary>
    /// <remarks>
    /// 只表示发现了问题，工具自身失败时不会返回 6。
    /// </remarks>
    public const int DiagnosticsFound = 6;

    /// <summary>
    /// 宿主拒绝管理请求
    /// </summary>
    /// <remarks>
    /// 覆盖未授权、拒绝执行、请求冲突与无法处理。
    /// </remarks>
    public const int HostRejected = 7;

    /// <summary>
    /// 用户中断
    /// </summary>
    /// <remarks>
    /// 沿用 shell 的 SIGINT 退出码。
    /// </remarks>
    public const int Canceled = 130;

    /// <summary>
    /// 退出码说明行
    /// </summary>
    /// <returns>逐行英文说明</returns>
    public static IReadOnlyList<string> DescribeAll() =>
    [
        "Exit codes:",
        $"  {Success} success",
        $"  {InternalError} internal failure, or the host could not serve the request",
        $"  {UsageError} usage or argument validation error",
        $"  {PackValidationError} pack validation error",
        $"  {SignatureTrustError} signature or trust material error",
        $"  {IOError} file or network IO error",
        $"  {DiagnosticsFound} diagnostics found problems that need attention",
        $"  {HostRejected} the host rejected the management request (unauthorized, refused, conflicting or unprocessable)",
        $"  {Canceled} canceled by the user",
    ];
}
