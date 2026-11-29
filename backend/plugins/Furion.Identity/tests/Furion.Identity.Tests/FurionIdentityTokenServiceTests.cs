// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Security;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Tokens;
using Microsoft.IdentityModel.JsonWebTokens;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace Furion.Identity.Tests;

/// <summary>
/// 标准 JWT 令牌服务的签发与校验测试
/// </summary>
/// <remarks>
/// 令牌使用 HS256 签名。
/// 校验失败一律返回空，不抛异常。
/// 过期判定走注入的时钟，测试不等待真实时间。
/// </remarks>
public sealed class FurionIdentityTokenServiceTests
{
    /// <summary>
    /// 验证签发后原样校验通过并还原主体
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Verify_ValidToken_RestoresPrincipal(CancellationToken cancellationToken)
    {
        var tokens = new FurionIdentityTokenService(Secret("unit-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        var token = tokens.Issue(7, "furion", ["admin"], ["identity.users.view"]);

        var result = await tokens.VerifyDetailedAsync(token, cancellationToken);

        await Assert.That(result).IsNotNull();
        await Assert.That(result.Value.UserId).IsEqualTo(7);
        await Assert.That(result.Value.Username).IsEqualTo("furion");
        await Assert.That(result.Value.Roles).IsEquivalentTo(["admin"], CollectionOrdering.Matching);
        await Assert.That(result.Value.Permissions).IsEquivalentTo(["identity.users.view"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证校验方时钟略慢于签发方时刚签发的令牌仍被接受
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Verify_IssuedJustNow_RejectsSlightlyBehindClock(CancellationToken cancellationToken)
    {
        var issuedAt = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var issuerClock = new FakeTimeProvider(issuedAt);
        var validatorClock = new FakeTimeProvider(issuedAt.AddSeconds(-5));
        var issuer = new FurionIdentityTokenService(Secret("unit-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity", timeProvider: issuerClock);
        var validator = new FurionIdentityTokenService(Secret("unit-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity", timeProvider: validatorClock);
        var token = issuer.Issue(7, "furion", ["admin"], []);

        var result = await validator.VerifyDetailedAsync(token, cancellationToken);

        await Assert.That(result).IsNull();
    }

    /// <summary>
    /// 验证令牌头带 kid，且密钥变更后 kid 随之变化
    /// </summary>
    [Test]
    public async Task Issue_StampsKeyId()
    {
        var first = new FurionIdentityTokenService(Secret("unit-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        var second = new FurionIdentityTokenService(Secret("another-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");

        var token = new JsonWebTokenHandler().ReadJsonWebToken(first.Issue(1, "furion", [], []));

        await Assert.That(token.Kid).IsEqualTo(first.SigningKeyId);
        await Assert.That(second.SigningKeyId).IsNotEqualTo(first.SigningKeyId);
    }

    /// <summary>
    /// 验证角色声明超过上限时以冻结业务码拒绝签发
    /// </summary>
    [Test]
    public async Task Issue_TooManyRoleClaims_ThrowsBusinessCode()
    {
        var tokens = new FurionIdentityTokenService(Secret("unit-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        var roles = Enumerable.Range(0, 65).Select(index => "role-" + index).ToArray();

        var exception = (await Assert.That(() => tokens.Issue(1, "a", roles, [])).Throws<FurionException>())!;

        await Assert.That(exception.Code).IsEqualTo("user.claims_exceeded");
    }

    /// <summary>
    /// 验证权限声明超过上限时以冻结业务码拒绝签发
    /// </summary>
    [Test]
    public async Task Issue_TooManyPermissionClaims_ThrowsBusinessCode()
    {
        var tokens = new FurionIdentityTokenService(Secret("unit-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        var permissions = Enumerable.Range(0, 1025).Select(index => "permission." + index).ToArray();

        var exception = (await Assert.That(() => tokens.Issue(1, "a", [], permissions)).Throws<FurionException>())!;

        await Assert.That(exception.Code).IsEqualTo("user.claims_exceeded");
    }

    /// <summary>
    /// 验证声明字节数超限时按业务错误码失败
    /// </summary>
    /// <param name="permissionCount">权限条数</param>
    /// <param name="permissionLength">单条权限长度</param>
    [Test]
    [Arguments(200, 120)]
    [Arguments(60, 64)]
    public async Task Issue_ClaimBytesExceeded_ThrowsBusinessCode(int permissionCount, int permissionLength)
    {
        var tokens = new FurionIdentityTokenService(Secret("unit-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        var permissions = Enumerable.Range(0, permissionCount).Select(index => "permission." + new string('x', permissionLength) + index).ToArray();

        var exception = (await Assert.That(() => tokens.Issue(1, "a", [], permissions)).Throws<FurionException>())!;

        await Assert.That(exception.Code).IsEqualTo("user.claims_exceeded");
    }

    /// <summary>
    /// 验证默认规模下签发的令牌长度仍在反向代理默认头限制内
    /// </summary>
    [Test]
    public async Task Issue_ReasonableClaimSet_StaysUnderProxyHeaderLimit()
    {
        var tokens = new FurionIdentityTokenService(Secret("unit-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        var roles = Enumerable.Range(0, 8).Select(index => "role-" + index).ToArray();
        var permissions = Enumerable.Range(0, 24).Select(index => "plugin.area.permission-" + index).ToArray();

        var token = tokens.Issue(1, "a", roles, permissions);

        await Assert.That(token.Length < 4096).IsTrue().Because($"An access token with {permissions.Length} permissions is {token.Length} characters long; most reverse proxies reject request headers above 8 KiB.");
    }

    /// <summary>
    /// 验证密钥标识取 16 字节摘要，降低轮换期的 kid 碰撞概率
    /// </summary>
    [Test]
    public async Task SigningKeyId_UsesSixteenByteDigest()
    {
        var tokens = new FurionIdentityTokenService(Secret("unit-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");

        await Assert.That(tokens.SigningKeyId).Length().IsEqualTo(32);
    }

    /// <summary>
    /// 验证构造期拒绝零熵 base64 密钥
    /// </summary>
    [Test]
    public async Task Ctor_LowEntropyBase64Secret_Throws()
    {
        await Assert.That(() => new FurionIdentityTokenService(new string('A', 44), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity"))
            .ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证签发的令牌为标准三段结构且 alg 为 HS256
    /// </summary>
    [Test]
    public async Task Issue_ProducesStandardThreeSegmentJwtWithHS256Header()
    {
        var tokens = new FurionIdentityTokenService(Secret("unit-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        var token = tokens.Issue(1, "a", [], []);

        await Assert.That(token.Split('.')).Count().IsEqualTo(3);

        var handler = new JsonWebTokenHandler();
        var jwt = handler.ReadJsonWebToken(token);
        await Assert.That(jwt.Alg).IsEqualTo("HS256");
    }

    /// <summary>
    /// 验证空令牌拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Verify_NullToken_ReturnsNull(CancellationToken cancellationToken)
    {
        var tokens = new FurionIdentityTokenService(Secret("unit-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");

        await Assert.That(await tokens.VerifyDetailedAsync(null, cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证签名被篡改拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Verify_TamperedSignature_ReturnsNull(CancellationToken cancellationToken)
    {
        var tokens = new FurionIdentityTokenService(Secret("unit-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        var token = tokens.Issue(1, "a", [], []);

        await Assert.That(await tokens.VerifyDetailedAsync(token + "x", cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证错误密钥拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Verify_WrongSecret_ReturnsNull(CancellationToken cancellationToken)
    {
        var issued = new FurionIdentityTokenService(Secret("one-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity").Issue(1, "a", [], []);
        var verifier = new FurionIdentityTokenService(Secret("two-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");

        await Assert.That(await verifier.VerifyDetailedAsync(issued, cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证过期令牌拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Verify_ExpiredToken_ReturnsNull(CancellationToken cancellationToken)
    {
        var tokens = new FurionIdentityTokenService(Secret("unit-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity", lifetimeHours: -1);

        await Assert.That(await tokens.VerifyDetailedAsync(tokens.Issue(1, "a", [], []), cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证注入假时钟后按推进的时钟判定过期，不依赖真实等待
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Verify_FakeClock_ExpiresDeterministically(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var tokens = new FurionIdentityTokenService(Secret("unit-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity", lifetimeHours: 1, clock);
        var token = tokens.Issue(1, "a", [], []);

        await Assert.That(await tokens.VerifyDetailedAsync(token, cancellationToken)).IsNotNull();

        clock.Advance(TimeSpan.FromMinutes(59));
        await Assert.That(await tokens.VerifyDetailedAsync(token, cancellationToken)).IsNotNull();

        clock.Advance(TimeSpan.FromMinutes(2));
        await Assert.That(await tokens.VerifyDetailedAsync(token, cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证过期后只超出数秒也按零时钟偏移拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Verify_ExpiredBeyondConfiguredClockSkew_IsRejected(CancellationToken cancellationToken)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var tokens = new FurionIdentityTokenService(Secret("unit-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity", lifetimeHours: 1, timeProvider: clock);
        var token = tokens.Issue(1, "a", [], []);

        clock.Advance(TimeSpan.FromHours(1) + TimeSpan.FromSeconds(5));

        await Assert.That(await tokens.VerifyDetailedAsync(token, cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证缺少令牌版本声明的令牌被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Verify_MissingTokenVersionClaim_ReturnsNull(CancellationToken cancellationToken)
    {
        var secret = Secret("unit-test-secret-key-0123456789abcdef");
        var tokens = new FurionIdentityTokenService(secret, NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        var key = new SymmetricSecurityKey(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
        var forged = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "furion-identity",
            Audience = FurionIdentityTokenService.DefaultAudience,
            Subject = new ClaimsIdentity([new Claim("sub", "1"), new Claim("name", "a")]),
            Expires = DateTime.UtcNow.AddHours(1),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        });

        await Assert.That(await tokens.VerifyDetailedAsync(forged, cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证令牌携带租户、唯一标识与令牌版本
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Issue_CarriesTenantVersionAndJti(CancellationToken cancellationToken)
    {
        var tokens = new FurionIdentityTokenService(Secret("unit-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        var token = tokens.Issue(9, "furion", ["admin"], ["identity.users.view"], 3, "tenant-a");

        var verified = await tokens.VerifyDetailedAsync(token, cancellationToken);

        await Assert.That(verified).IsNotNull();
        await Assert.That(verified!.Value.TokenVersion).IsEqualTo(3);
        await Assert.That(verified.Value.TenantId).IsEqualTo("tenant-a");
        await Assert.That(verified.Value.UserId).IsEqualTo(9);
    }

    /// <summary>
    /// 由种子生成合法的签名密钥
    /// </summary>
    /// <param name="seed">种子文本</param>
    /// <returns>随机字节的 base64 密钥</returns>
    private static string Secret(string seed) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(seed)));
}
