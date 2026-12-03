// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.ComponentModel.DataAnnotations;

namespace Furion.Identity;

/// <summary>
/// 身份认证插件选项
/// </summary>
/// <remarks>
/// 绑定配置节 <c>Furion:Plugins:{插件标识}</c>。
/// </remarks>
public sealed class FurionIdentityOptions : IValidatableObject
{
    /// <summary>
    /// 令牌有效期，单位小时
    /// </summary>
    /// <remarks>
    /// 默认 12 小时，允许 1 到 8760 小时。
    /// </remarks>
    [Range(1, 8760, ErrorMessage = "TokenLifetimeHours must be between 1 and 8760 hours.")]
    public int TokenLifetimeHours { get; set; } = 12;

    /// <summary>
    /// 刷新令牌有效期，单位天
    /// </summary>
    /// <remarks>
    /// 默认 7 天，允许 1 到 365 天。
    /// </remarks>
    [Range(1, 365, ErrorMessage = "RefreshTokenLifetimeDays must be between 1 and 365 days.")]
    public int RefreshTokenLifetimeDays { get; set; } = 7;

    /// <summary>
    /// 刷新令牌所属会话的绝对有效期，单位天
    /// </summary>
    /// <remarks>
    /// 默认 30 天，允许 1 到 365 天，且不得小于刷新令牌有效期。
    /// 轮换不延长这个期限，到期后刷新立即失效。
    /// </remarks>
    [Range(1, 365, ErrorMessage = "RefreshTokenAbsoluteLifetimeDays must be between 1 and 365 days.")]
    public int RefreshTokenAbsoluteLifetimeDays { get; set; } = 30;

    /// <summary>
    /// 登录审计保留天数
    /// </summary>
    /// <remarks>
    /// 默认 30 天，允许 1 到 3650 天，更早的审计记录会被删除。
    /// </remarks>
    [Range(1, 3650, ErrorMessage = "AuthAuditRetentionDays must be between 1 and 3650 days.")]
    public int AuthAuditRetentionDays { get; set; } = 30;

    /// <summary>
    /// 数据库连接字符串
    /// </summary>
    /// <remarks>
    /// 为空时使用插件数据目录下按插件标识命名的 SQLite 库文件。
    /// 非空时必须是 SQLite 连接串。
    /// </remarks>
    public string? ConnectionString { get; set; }

    /// <summary>
    /// 启动时是否自动迁移数据库
    /// </summary>
    /// <remarks>
    /// 默认真，失败记错误日志并使插件进入 <see cref="Furion.Plugins.Registry.FurionPluginState.Failed" /> 状态。
    /// </remarks>
    public bool AutoMigrate { get; set; } = true;

    /// <summary>
    /// 是否在非开发环境也创建或修复初始管理员
    /// </summary>
    /// <remarks>
    /// 默认假，开发环境自动创建或修复初始管理员。
    /// 非开发环境默认不创建也不修复，需要初始管理员时临时设为真。
    /// 登录后立即改密并改回假。
    /// </remarks>
    public bool SeedInitialAdmin { get; set; }

    /// <summary>
    /// 令牌签名密钥
    /// </summary>
    /// <remarks>
    /// 为空时首次启动自动生成 32 个随机字节，存到插件数据目录，重启复用。
    /// 非空时必须是至少 32 个随机字节的 base64 编码，不能用人工口令。
    /// </remarks>
    public string? TokenSigningSecret { get; set; }

    /// <summary>
    /// 令牌签发方，写入令牌并参与校验
    /// </summary>
    /// <remarks>
    /// 空时取插件自身的运行时插件标识。
    /// </remarks>
    public string? TokenIssuer { get; set; }

    /// <summary>
    /// 令牌受众，即令牌允许的使用方
    /// </summary>
    /// <remarks>
    /// 空时取令牌服务默认受众 <c>furion</c>。
    /// </remarks>
    public string? TokenAudience { get; set; }

    /// <summary>
    /// 口令硬性长度上限
    /// </summary>
    /// <remarks>
    /// 值为 128 个字符，登录、改密、重置与请求模型共用同一上限。
    /// 口令最小长度不得超过 128，超过时选项校验失败。
    /// </remarks>
    public const int PasswordMaximumLength = 128;

    /// <summary>
    /// 口令最小长度
    /// </summary>
    /// <remarks>
    /// 默认 8，允许 1 到 1024，且不得超过 <see cref="PasswordMaximumLength"/>。
    /// </remarks>
    [Range(1, 1024, ErrorMessage = "PasswordRequiredLength must be between 1 and 1024.")]
    public int PasswordRequiredLength { get; set; } = 8;

    /// <summary>
    /// 口令是否必须包含数字，默认真
    /// </summary>
    public bool PasswordRequireDigit { get; set; } = true;

    /// <summary>
    /// 口令是否必须包含小写字母，默认真
    /// </summary>
    public bool PasswordRequireLowercase { get; set; } = true;

    /// <summary>
    /// 口令是否必须包含大写字母，默认真
    /// </summary>
    public bool PasswordRequireUppercase { get; set; } = true;

    /// <summary>
    /// 口令是否必须包含非字母数字字符，默认真
    /// </summary>
    public bool PasswordRequireNonAlphanumeric { get; set; } = true;

    /// <summary>
    /// 口令散列迭代次数
    /// </summary>
    /// <remarks>
    /// 默认 100000，允许 1000 到 10000000。
    /// </remarks>
    [Range(1000, 10_000_000, ErrorMessage = "PasswordHashIterations must be between 1000 and 10000000.")]
    public int PasswordHashIterations { get; set; } = 100_000;

    /// <summary>
    /// 原生账号锁定前的连续失败次数
    /// </summary>
    /// <remarks>
    /// 默认 5，允许 1 到 100。
    /// </remarks>
    [Range(1, 100, ErrorMessage = "LockoutMaxFailedAccessAttempts must be between 1 and 100.")]
    public int LockoutMaxFailedAccessAttempts { get; set; } = 5;

    /// <summary>
    /// 原生账号锁定时长，单位分钟
    /// </summary>
    /// <remarks>
    /// 默认 5 分钟，允许 1 到 1440 分钟。
    /// </remarks>
    [Range(1, 1440, ErrorMessage = "LockoutDurationMinutes must be between 1 and 1440.")]
    public int LockoutDurationMinutes { get; set; } = 5;

    /// <summary>
    /// 校验跨属性约束
    /// </summary>
    /// <param name="validationContext">校验上下文</param>
    /// <returns>校验结果</returns>
    IEnumerable<ValidationResult> IValidatableObject.Validate(ValidationContext validationContext)
    {
        if (!string.IsNullOrWhiteSpace(TokenSigningSecret) && !IsRandomBase64(TokenSigningSecret))
        {
            yield return new ValidationResult(
                "TokenSigningSecret must be the base64 encoding of at least 32 random bytes; generate one with openssl rand -base64 32, or leave it empty to let the host generate and persist one.",
                [nameof(TokenSigningSecret)]);
        }

        if (RefreshTokenAbsoluteLifetimeDays < RefreshTokenLifetimeDays)
        {
            yield return new ValidationResult(
                "RefreshTokenAbsoluteLifetimeDays must be greater than or equal to RefreshTokenLifetimeDays.",
                [nameof(RefreshTokenAbsoluteLifetimeDays)]);
        }

        if (PasswordRequiredLength > PasswordMaximumLength)
        {
            yield return new ValidationResult(
                $"PasswordRequiredLength must not exceed the password hard limit of {PasswordMaximumLength} characters.",
                [nameof(PasswordRequiredLength)]);
        }
    }

    /// <summary>
    /// 判断密钥是否为随机 base64 编码
    /// </summary>
    /// <remarks>
    /// 解码后不足 32 字节或不同字节数不足 16 时返回假。
    /// </remarks>
    /// <param name="secret">密钥文本</param>
    /// <returns>解码长度与不同字节数都达标返回真</returns>
    internal static bool IsRandomBase64(string secret)
    {
        var buffer = new byte[secret.Length];
        if (!Convert.TryFromBase64String(secret, buffer, out var written) || written < 32)
        {
            return false;
        }

        var distinct = 0;
        Span<bool> seen = stackalloc bool[256];
        for (var index = 0; index < written; index++)
        {
            var value = buffer[index];
            if (seen[value])
            {
                continue;
            }

            seen[value] = true;
            distinct++;
        }

        return distinct >= 16;
    }
}
