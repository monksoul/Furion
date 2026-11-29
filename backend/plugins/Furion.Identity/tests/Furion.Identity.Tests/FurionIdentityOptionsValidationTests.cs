// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份选项的数据注解校验测试
/// </summary>
/// <remarks>
/// 令牌有效期、刷新令牌有效期与审计保留天数必须在允许区间内。
/// 校验在读取选项值时触发。
/// </remarks>
public sealed class FurionIdentityOptionsValidationTests
{
    /// <summary>
    /// 验证插件选项映射到原生口令策略、锁定与散列迭代数
    /// </summary>
    [Test]
    public async Task AddStores_MapsNativeIdentityOptions()
    {
        var plugin = new FurionIdentityOptions
        {
            PasswordRequiredLength = 12,
            PasswordRequireDigit = false,
            PasswordRequireLowercase = false,
            PasswordRequireUppercase = false,
            PasswordRequireNonAlphanumeric = false,
            PasswordHashIterations = 200_000,
            LockoutMaxFailedAccessAttempts = 4,
            LockoutDurationMinutes = 9
        };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IOptions<FurionIdentityOptions>>(Options.Create(plugin));
        FurionIdentityModule.AddStores(services);
        using var provider = services.BuildServiceProvider();

        var identity = provider.GetRequiredService<IOptions<IdentityOptions>>().Value;
        await Assert.That(identity.Password.RequiredLength).IsEqualTo(12);
        await Assert.That(identity.Password.RequireDigit).IsFalse();
        await Assert.That(identity.Password.RequireLowercase).IsFalse();
        await Assert.That(identity.Password.RequireUppercase).IsFalse();
        await Assert.That(identity.Password.RequireNonAlphanumeric).IsFalse();
        await Assert.That(identity.Lockout.AllowedForNewUsers).IsTrue();
        await Assert.That(identity.Lockout.MaxFailedAccessAttempts).IsEqualTo(4);
        await Assert.That(identity.Lockout.DefaultLockoutTimeSpan).IsEqualTo(TimeSpan.FromMinutes(9));
        await Assert.That(provider.GetRequiredService<IOptions<PasswordHasherOptions>>().Value.IterationCount).IsEqualTo(200_000);
    }

    /// <summary>
    /// 验证令牌有效期越界时选项校验失败
    /// </summary>
    /// <param name="tokenLifetimeHours">令牌有效期小时数</param>
    [Test]
    [Arguments(0)]
    [Arguments(8761)]
    public async Task Options_TokenLifetimeOutOfRange_FailValidation(int tokenLifetimeHours)
    {
        using var provider = Build(options => options.TokenLifetimeHours = tokenLifetimeHours);

        await Assert.That(() => _ = provider.GetRequiredService<IOptions<FurionIdentityOptions>>().Value).ThrowsExactly<OptionsValidationException>();
    }

    /// <summary>
    /// 验证零熵 base64 密钥被选项校验拒绝
    /// </summary>
    [Test]
    public async Task TokenSigningSecret_LowEntropyBase64_IsRejected()
    {
        using var provider = Build(options => options.TokenSigningSecret = new string('A', 44));

        await Assert.That(() => _ = provider.GetRequiredService<IOptions<FurionIdentityOptions>>().Value).ThrowsExactly<OptionsValidationException>();
    }

    /// <summary>
    /// 验证随机字节的 base64 密钥被选项校验接受
    /// </summary>
    [Test]
    public async Task TokenSigningSecret_RandomBase64_IsAccepted()
    {
        using var provider = Build(options => options.TokenSigningSecret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

        await Assert.That(() => _ = provider.GetRequiredService<IOptions<FurionIdentityOptions>>().Value).ThrowsNothing();
    }

    /// <summary>
    /// 验证非正刷新令牌有效期被特性校验拒绝
    /// </summary>
    [Test]
    public async Task Options_NonPositiveRefreshLifetime_FailValidation()
    {
        using var provider = Build(options => options.RefreshTokenLifetimeDays = -1);

        await Assert.That(() => _ = _ = provider.GetRequiredService<IOptions<FurionIdentityOptions>>().Value).ThrowsExactly<OptionsValidationException>();
    }

    /// <summary>
    /// 验证超出上限的刷新令牌有效期被特性校验拒绝
    /// </summary>
    [Test]
    public async Task Options_RefreshLifetimeAboveUpperBound_FailValidation()
    {
        using var provider = Build(options => options.RefreshTokenLifetimeDays = 366);

        await Assert.That(() => _ = _ = provider.GetRequiredService<IOptions<FurionIdentityOptions>>().Value).ThrowsExactly<OptionsValidationException>();
    }

    /// <summary>
    /// 验证超出上限的审计保留天数被特性校验拒绝
    /// </summary>
    [Test]
    public async Task Options_AuditRetentionAboveUpperBound_FailValidation()
    {
        using var provider = Build(options => options.AuthAuditRetentionDays = 3651);

        await Assert.That(() => _ = _ = provider.GetRequiredService<IOptions<FurionIdentityOptions>>().Value).ThrowsExactly<OptionsValidationException>();
    }

    /// <summary>
    /// 验证绝对有效期短于刷新有效期时跨属性校验拒绝
    /// </summary>
    [Test]
    public async Task Options_AbsoluteLifetimeShorterThanRefresh_FailValidation()
    {
        using var provider = Build(options =>
        {
            options.RefreshTokenLifetimeDays = 10;
            options.RefreshTokenAbsoluteLifetimeDays = 9;
        });

        await Assert.That(() => _ = _ = provider.GetRequiredService<IOptions<FurionIdentityOptions>>().Value).ThrowsExactly<OptionsValidationException>();
    }

    /// <summary>
    /// 验证口令最小长度超过硬性上限时跨属性校验拒绝
    /// </summary>
    [Test]
    public async Task Options_PasswordRequiredLengthAboveHardLimit_FailValidation()
    {
        using var provider = Build(options => options.PasswordRequiredLength = FurionIdentityOptions.PasswordMaximumLength + 1);

        await Assert.That(() => _ = provider.GetRequiredService<IOptions<FurionIdentityOptions>>().Value).ThrowsExactly<OptionsValidationException>();
    }

    /// <summary>
    /// 验证口令最小长度等于硬性上限时通过校验
    /// </summary>
    [Test]
    public async Task Options_PasswordRequiredLengthAtHardLimit_IsAccepted()
    {
        using var provider = Build(options => options.PasswordRequiredLength = FurionIdentityOptions.PasswordMaximumLength);

        await Assert.That(() => _ = provider.GetRequiredService<IOptions<FurionIdentityOptions>>().Value).ThrowsNothing();
    }

    /// <summary>
    /// 构建带官方数据注解验证的选项提供器
    /// </summary>
    /// <param name="configure">选项配置</param>
    /// <returns>服务提供器</returns>
    private static ServiceProvider Build(Action<FurionIdentityOptions> configure)
    {
        var services = new ServiceCollection();
        services.AddOptions<FurionIdentityOptions>().Configure(configure).ValidateDataAnnotations();
        return services.BuildServiceProvider();
    }
}
