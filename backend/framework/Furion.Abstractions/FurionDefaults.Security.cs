// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections.Frozen;

namespace Furion;

/// <summary>
/// 框架内置的默认值常量
/// </summary>
/// <remarks>
/// 本分部定义密钥识别与安全默认常量。
/// </remarks>
public static partial class FurionDefaults
{
    /// <summary>
    /// 机密配置键名标记词
    /// </summary>
    /// <remarks>
    /// 键名不区分大小写命中标记词即视为机密，短词只在词边界命中。
    /// <c>apikey</c> 这类无分隔复合词也算机密。
    /// 检视面只回答是否已配置，<c>isSecret</c> 声明的键同样打码。
    /// </remarks>
    public static readonly FrozenSet<string> SecretConfigurationKeyMarkers = FrozenSet.ToFrozenSet(["password", "pwd", "secret", "token", "key", "credential", "connectionstring", "sas", "apikey", "secretkey", "accesskey", "privatekey", "signingkey", "encryptionkey", "masterkey", "clientkey", "sshkey"]);

    /// <summary>
    /// 受保护配置键名标记词
    /// </summary>
    /// <remarks>
    /// 键名不区分大小写包含任一标记词即视为受保护键。
    /// 运行时写入和删除都被拒绝，只能在配置文件里设置并重启生效。
    /// </remarks>
    internal static readonly FrozenSet<string> ProtectedConfigurationKeyMarkers = FrozenSet.ToFrozenSet(["tokensigningsecret", "trustedauthors", "trustpolicy"]);

    /// <summary>
    /// 受保护的配置节与键前缀
    /// </summary>
    /// <remarks>
    /// 命中前缀的整节都不允许在运行时改写。
    /// 请求安全、插件授权默认极性、包完整性与信任策略只能在配置文件里设置并重启生效。
    /// </remarks>
    internal static readonly FrozenSet<string> ProtectedConfigurationKeyPrefixes = FrozenSet.ToFrozenSet(
    [
        "Furion:RequestSecurity",
        "Furion:Security",
        "Furion:Tenant",
        "Furion:PluginHost:RequirePackageIntegrity",
        "Furion:PluginHost:PackageTrustPolicy"
    ]);

    /// <summary>
    /// 租户解析配置节名
    /// </summary>
    public const string TenancyConfigurationSectionName = "Furion:Tenant";

    /// <summary>
    /// 租户键限定分隔符
    /// </summary>
    /// <remarks>
    /// 键写成 {tenantId}@{key}，路径写成 {tenantId}/{path}。
    /// </remarks>
    public const char TenantKeySeparator = '@';

    /// <summary>
    /// 默认租户声明类型
    /// </summary>
    /// <remarks>
    /// <see cref="FurionTenantOptions.ClaimType" /> 的默认，宿主可改写或关闭。
    /// </remarks>
    public const string TenantClaimType = "tenant_id";

    /// <summary>
    /// 用户显示名声明类型
    /// </summary>
    /// <remarks>
    /// 缺失时回退到 <c>ClaimTypes.Name</c>。
    /// </remarks>
    public const string DisplayNameClaimType = "furion:display_name";

    /// <summary>
    /// 强制改密声明类型
    /// </summary>
    public const string MustChangePasswordClaimType = "furion:must_change_password";

    /// <summary>
    /// 令牌所属域声明类型
    /// </summary>
    /// <remarks>
    /// 大脑在校验通过后写入主体，值为令牌签发插件标识。
    /// </remarks>
    public const string RealmClaimType = "furion:realm";

    /// <summary>
    /// 默认宿主域权威插件标识
    /// </summary>
    /// <remarks>
    /// 宿主未配置 <c>Furion:Security:HostRealmPluginId</c> 时使用。
    /// </remarks>
    public const string DefaultHostRealmPluginId = "furion-identity";

    /// <summary>
    /// 权限声明类型
    /// </summary>
    /// <remarks>
    /// 完整权限码写在声明里，按整串比较。
    /// </remarks>
    public const string PermissionClaimType = "furion:permission";

    /// <summary>
    /// 通配权限标识
    /// </summary>
    /// <remarks>
    /// 持有本权限码的用户通过所有权限检查。
    /// </remarks>
    public const string WildcardPermission = "*";

    /// <summary>
    /// 常用租户请求头名
    /// </summary>
    /// <remarks>
    /// 开启租户请求头来源时，把 <see cref="FurionTenantOptions.HeaderName"/> 设为该名称。
    /// 不设置表示关闭请求头来源。
    /// </remarks>
    public const string TenantHeaderName = "X-Furion-Tenant";

    /// <summary>
    /// 请求完整性验签请求体上限
    /// </summary>
    /// <remarks>
    /// 请求体超过本值即按 413 拒绝。
    /// </remarks>
    public static readonly long MaxSignedBodyBytes = 1024 * 1024;

    /// <summary>
    /// Bearer 令牌前缀
    /// </summary>
    /// <remarks>
    /// 含尾随空格。
    /// </remarks>
    public const string BearerPrefix = "Bearer ";

    /// <summary>
    /// Bearer 令牌认证方案名
    /// </summary>
    /// <remarks>
    /// 插件声明 <c>[Authorize]</c> 特性或宿主显式指定方案时用本常量。
    /// </remarks>
    public const string BearerAuthenticationScheme = "FurionBearer";

    /// <summary>
    /// 插件认证方式的原生认证方案名
    /// </summary>
    /// <remarks>
    /// 全部插件认证方式的登录、回调与跳转共用一个原生方案承载。
    /// 目标插件按当前请求的调用描述解析。
    /// </remarks>
    public const string ProviderAuthenticationScheme = "Furion.Provider";

    /// <summary>
    /// 请求完整性时间戳头名
    /// </summary>
    public const string RequestSignatureTimestampHeader = "X-Furion-Timestamp";

    /// <summary>
    /// 请求完整性随机串头名
    /// </summary>
    public const string RequestSignatureNonceHeader = "X-Furion-Nonce";

    /// <summary>
    /// 请求完整性签名头名
    /// </summary>
    public const string RequestSignatureHeader = "X-Furion-Signature";

    /// <summary>
    /// 请求完整性签名算法前缀
    /// </summary>
    public const string RequestSignaturePrefix = "hmac-sha256=";

    /// <summary>
    /// 插件互调请求里表示调用方标识的请求头名
    /// </summary>
    public const string PluginCallCallerHeader = "X-Furion-Caller";

    /// <summary>
    /// 插件调用时间戳头名
    /// </summary>
    public const string PluginCallTimestampHeader = "X-Furion-Interop-Timestamp";

    /// <summary>
    /// 插件调用随机串头名
    /// </summary>
    public const string PluginCallNonceHeader = "X-Furion-Interop-Nonce";

    /// <summary>
    /// 插件互调请求里表示调用层数的请求头名
    /// </summary>
    public const string PluginCallDepthHeader = "X-Furion-Interop-Depth";

    /// <summary>
    /// 插件调用签名头名
    /// </summary>
    public const string PluginCallSignatureHeader = "X-Furion-Interop-Signature";

    /// <summary>
    /// 插件调用签名算法前缀
    /// </summary>
    public const string PluginCallSignaturePrefix = "sha256=";

    /// <summary>
    /// 插件调用防重放窗口秒数
    /// </summary>
    internal static readonly int PluginCallReplayWindowSeconds = 300;

    /// <summary>
    /// 插件调用随机串字节数
    /// </summary>
    internal static readonly int PluginCallNonceBytes = 16;

    /// <summary>
    /// 插件调用密钥字节数
    /// </summary>
    internal static readonly int PluginCallKeyBytes = 32;

    /// <summary>
    /// 插件调用链深度上限默认值
    /// </summary>
    /// <remarks>
    /// <see cref="FurionPluginCallOptions.MaxDepth" /> 的默认，超限即拒绝。
    /// </remarks>
    internal static readonly int MaxPluginCallDepth = 8;
}
