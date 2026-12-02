// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Plugins.Registry;

/// <summary>
/// 已安装插件的运行记录
/// </summary>
/// <remarks>
/// 要换安装目录或状态时用 with 表达式得到新副本。
/// 原记录保持不变。
/// </remarks>
public sealed record FurionPluginRecord
{
    /// <summary>
    /// 插件标识
    /// </summary>
    public required string PluginId { get; init; }

    /// <summary>
    /// 插件清单
    /// </summary>
    public required FurionPluginManifest Manifest { get; init; }

    /// <summary>
    /// 当前运行状态
    /// </summary>
    public required FurionPluginState State { get; init; }

    /// <summary>
    /// 安装目录
    /// </summary>
    public required string InstallPath { get; init; }

    /// <summary>
    /// 安装时间，UTC 时间
    /// </summary>
    public required DateTimeOffset InstalledAtUtc { get; init; }

    /// <summary>
    /// 失败摘要
    /// </summary>
    /// <remarks>
    /// 只在状态为 <see cref="FurionPluginState.Failed" /> 时有值。
    /// </remarks>
    public string? Failure { get; init; }

    /// <summary>
    /// 是否携带作者签名
    /// </summary>
    /// <remarks>
    /// 为假即未签名，能否安装由宿主信任策略决定。
    /// </remarks>
    public bool Signed => Signature is not null;

    /// <summary>
    /// 作者签名信息
    /// </summary>
    /// <remarks>
    /// 没有签名时为空。
    /// </remarks>
    public FurionPluginSignature? Signature { get; init; }

    /// <summary>
    /// 作者信任状态
    /// </summary>
    /// <remarks>
    /// 默认未签名。
    /// 安装后只会是未签名、签名有效且受信、签名有效但不受信三类。
    /// 签名无效的包安装时就被拒绝，不会留下记录。
    /// </remarks>
    public FurionPackageTrustStatus TrustStatus { get; init; } = FurionPackageTrustStatus.Unsigned;

    /// <summary>
    /// 入口程序集相对路径
    /// </summary>
    /// <remarks>
    /// 进程内插件的入口程序集相对安装目录的路径。
    /// 多目标包取实际命中的层目录路径。
    /// </remarks>
    public string? Entry { get; init; }
}
