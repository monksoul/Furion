// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tool;

/// <summary>
/// 命令行工具的稳定错误码
/// </summary>
/// <remarks>
/// CLI 自身的通用错误码，发布后不再更改。
/// </remarks>
internal static class CliErrorCodes
{
    /// <summary>
    /// 用法错误
    /// </summary>
    public const string Usage = "cli.usage";

    /// <summary>
    /// 操作被取消
    /// </summary>
    public const string Canceled = "cli.canceled";

    /// <summary>
    /// 包文件不存在
    /// </summary>
    public const string PackageNotFound = "cli.package_not_found";

    /// <summary>
    /// 包文件不可读或路径是目录
    /// </summary>
    public const string PackageUnreadable = "cli.package_unreadable";

    /// <summary>
    /// 输出包写入失败
    /// </summary>
    public const string OutputUnwritable = "cli.io.output_unwritable";

    /// <summary>
    /// 包文件超过客户端上传上限
    /// </summary>
    public const string PackageTooLarge = "cli.package_too_large";

    /// <summary>
    /// 文件或网络 IO 失败
    /// </summary>
    public const string IoFailure = "cli.io_failure";

    /// <summary>
    /// 管理面请求超时
    /// </summary>
    public const string ManagementTimeout = "cli.management_timeout";

    /// <summary>
    /// 管理面不可达
    /// </summary>
    public const string ManagementUnreachable = "cli.management_unreachable";

    /// <summary>
    /// 本地文件或目录拒绝访问
    /// </summary>
    public const string AccessDenied = "cli.access_denied";

    /// <summary>
    /// 管理面拒绝访问
    /// </summary>
    public const string ManagementUnauthorized = "cli.management_unauthorized";

    /// <summary>
    /// 管理面拒绝请求
    /// </summary>
    public const string ManagementRefused = "cli.management_refused";

    /// <summary>
    /// 宿主没有暴露管理面端点
    /// </summary>
    public const string ManagementEndpointMissing = "cli.management_endpoint_missing";

    /// <summary>
    /// dotnet 子命令超时
    /// </summary>
    public const string DotnetTimeout = "cli.dotnet_timeout";

    /// <summary>
    /// dotnet 子进程失败
    /// </summary>
    public const string DotnetFailed = "cli.dotnet_failed";

    /// <summary>
    /// 未预期的内部失败
    /// </summary>
    public const string InternalFailure = "cli.internal_failure";
}
