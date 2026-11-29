// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting;

/// <summary>
/// 插件安装选项
/// </summary>
/// <remarks>
/// 控制依赖处理、升级与安装后是否启用。
/// 用对象初始化器设置，改其中几项时用 <c>with</c> 复制出新实例。
/// </remarks>
public sealed record FurionInstallOptions
{
    /// <summary>
    /// 是否自动安装缺失依赖，默认真
    /// </summary>
    public bool AutoInstallDependencies { get; init; } = true;

    /// <summary>
    /// 是否自动启用被禁用的依赖，默认真
    /// </summary>
    public bool AutoEnableDependencies { get; init; } = true;

    /// <summary>
    /// 已装同标识插件时是否升级重装，默认真
    /// </summary>
    public bool ReplaceExisting { get; init; } = true;

    /// <summary>
    /// 是否允许安装低于已装版本的降级包，默认假
    /// </summary>
    /// <remarks>
    /// 降级可能让数据格式不兼容。
    /// 插件自己能迁移数据时才显式置真。
    /// </remarks>
    public bool AllowDowngrade { get; init; }

    /// <summary>
    /// 安装后是否立即启用，默认真
    /// </summary>
    /// <remarks>
    /// 只想先装好、稍后再启用时显式置假。
    /// </remarks>
    public bool ActivateAfterInstall { get; init; } = true;

    /// <summary>
    /// 是否允许覆盖或升级系统级插件，默认假
    /// </summary>
    /// <remarks>
    /// 已安装的系统级插件被替换或升级时必须显式置真。
    /// 首次安装系统级插件不受本开关限制。
    /// </remarks>
    public bool AllowSystem { get; init; }

    /// <summary>
    /// 是否由随宿主分发的通道安装，默认假
    /// </summary>
    /// <remarks>
    /// 只在随宿主分发的安装中置真。
    /// </remarks>
    internal bool ChannelTrusted { get; init; }

    /// <summary>
    /// 已认证管理员是否对本次安装放行未签名包
    /// </summary>
    /// <remarks>
    /// 默认假，仅放行清单无签名的包。
    /// 不改变作者不受信的判定，也不授予保留标识与特权挂载槽。
    /// </remarks>
    public bool AllowUnsigned { get; init; }

    /// <summary>
    /// 已认证管理员是否强制占用保留身份
    /// </summary>
    /// <remarks>
    /// 默认假，只有受信管理面在管理员确认保留身份告警后才置真。
    /// 只解锁保留标识前缀与 <c>root</c>、<c>admin</c> 特权挂载槽，不代表签名可信。
    /// 大脑自身标识永远不被本标志放行。
    /// </remarks>
    public bool OverrideReservedIdentity { get; init; }

    /// <summary>
    /// 本次安装的已认证操作者名
    /// </summary>
    /// <remarks>
    /// 只在强制放行保留身份时记入审计。
    /// 受信管理面从认证主体取用户名填入，未经管理面发起的安装为空。
    /// </remarks>
    public string? AuditOperator { get; init; }
}
