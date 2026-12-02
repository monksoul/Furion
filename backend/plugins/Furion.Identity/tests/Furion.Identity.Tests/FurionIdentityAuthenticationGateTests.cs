// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Furion.Tenancy;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

namespace Furion.Identity.Tests;

/// <summary>
/// 认证校验与权限检查的测试
/// </summary>
/// <remarks>
/// 合法令牌还原为原生主体，非法令牌不返回主体。
/// 停用用户或吊销版本后，旧令牌立即失效。
/// 权限声明缺失时具体权限拒绝，空权限只要求已登录。
/// </remarks>
public sealed class FurionIdentityAuthenticationGateTests
{
    /// <summary>
    /// 验证合法令牌还原为带声明的已认证主体
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ValidateTokenAsync_ValidToken_ProducesPrincipal(CancellationToken cancellationToken)
    {
        var tokens = new FurionIdentityTokenService(Secret("gate-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        var gate = new FurionIdentityAuthenticationGate(tokens, CreateContext(9), new HostTenant());
        var token = tokens.Issue(9, "furion", ["admin"], ["identity.users.view"]);

        var principal = await gate.ValidateTokenAsync(token, cancellationToken);

        await Assert.That(principal).IsNotNull();
        await Assert.That(principal!.FindFirst(ClaimTypes.NameIdentifier)!.Value).IsEqualTo("9");
        await Assert.That(principal.FindFirst(ClaimTypes.Name)!.Value).IsEqualTo("furion");
        await Assert.That(principal.Identity!.IsAuthenticated).IsTrue();
        await Assert.That(principal.Claims).Contains(claim => claim.Type == ClaimTypes.Role && claim.Value == "admin");
        await Assert.That(principal.Claims).Contains(claim => claim.Type == FurionIdentityAuthenticationGate.PermissionClaimType && claim.Value == "identity.users.view");
    }

    /// <summary>
    /// 验证必须先修改口令的用户仍能认证但权限检查失败关闭
    /// </summary>
    /// <remarks>
    /// 认证仍成功并带必须先修改口令标记。
    /// 权限检查对非空权限返回假，所需权限为空时返回真。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CheckPermissionAsync_MustChangePassword_DeniesPermissions(CancellationToken cancellationToken)
    {
        var tokens = new FurionIdentityTokenService(Secret("gate-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        using var db = CreateContext(9);
        var user = db.Users.Single(candidate => candidate.Id == 1);
        user.MustChangePassword = true;
        await db.SaveChangesAsync(cancellationToken);
        var gate = new FurionIdentityAuthenticationGate(tokens, db, new HostTenant());

        var principal = await gate.ValidateTokenAsync(tokens.Issue(1, "a", ["admin"], ["identity.users.view"]), cancellationToken);

        await Assert.That(principal!.FindFirst(FurionIdentityAuthenticationGate.MustChangePasswordClaimType)).IsNotNull()
            .Because("the bearer principal must carry the password-change-required flag.");
        await Assert.That(await gate.CheckPermissionAsync(principal, "identity.users.view", cancellationToken)).IsFalse()
            .Because("management permissions must stay closed until the initial password is replaced.");
        await Assert.That(await gate.CheckPermissionAsync(principal, string.Empty, cancellationToken)).IsTrue();
    }

    /// <summary>
    /// 验证无需修改口令的用户权限检查照常放行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CheckPermissionAsync_PasswordChanged_AllowsPermissions(CancellationToken cancellationToken)
    {
        var tokens = new FurionIdentityTokenService(Secret("gate-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        using var db = CreateContext(9);
        var gate = new FurionIdentityAuthenticationGate(tokens, db, new HostTenant());

        var principal = await gate.ValidateTokenAsync(tokens.Issue(1, "a", ["admin"], ["identity.users.view"]), cancellationToken);

        await Assert.That(principal!.FindFirst(FurionIdentityAuthenticationGate.MustChangePasswordClaimType)).IsNull();
        await Assert.That(await gate.CheckPermissionAsync(principal, "identity.users.view", cancellationToken)).IsTrue();
    }

    /// <summary>
    /// 验证非法令牌不返回主体
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ValidateTokenAsync_InvalidToken_ReturnsNull(CancellationToken cancellationToken)
    {
        var gate = new FurionIdentityAuthenticationGate(new FurionIdentityTokenService(Secret("gate-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity"), CreateContext(9), new HostTenant());

        await Assert.That(await gate.ValidateTokenAsync("nope", cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证权限校验按声明权限与父级继承判定
    /// </summary>
    /// <param name="issuedPermission">签发的权限</param>
    /// <param name="allowedPermission">允许的权限</param>
    /// <param name="deniedPermission">拒绝的权限</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("identity.users.view", "identity.users.view", "identity.roles.manage")]
    [Arguments("identity.roles.manage", "identity.roles.view", "identity.users.manage")]
    public async Task CheckPermissionAsync_FollowsDeclaredPermission(string issuedPermission, string allowedPermission, string deniedPermission, CancellationToken cancellationToken)
    {
        var tokens = new FurionIdentityTokenService(Secret("gate-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        var gate = new FurionIdentityAuthenticationGate(tokens, CreateContext(9), new HostTenant());
        var principal = await gate.ValidateTokenAsync(tokens.Issue(1, "a", ["admin"], [issuedPermission]), cancellationToken);

        await Assert.That(await gate.CheckPermissionAsync(principal!, allowedPermission, cancellationToken)).IsTrue();
        await Assert.That(await gate.CheckPermissionAsync(principal!, deniedPermission, cancellationToken)).IsFalse();
    }

    /// <summary>
    /// 验证无权限声明时具体权限拒绝而空权限放行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CheckPermissionAsync_NoPermissionClaim_FallsBackToLogin(CancellationToken cancellationToken)
    {
        var tokens = new FurionIdentityTokenService(Secret("gate-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        var gate = new FurionIdentityAuthenticationGate(tokens, CreateContext(9), new HostTenant());
        var principal = await gate.ValidateTokenAsync(tokens.Issue(1, "a", [], []), cancellationToken);

        await Assert.That(await gate.CheckPermissionAsync(principal!, "identity.users.view", cancellationToken)).IsFalse();
        await Assert.That(await gate.CheckPermissionAsync(principal!, string.Empty, cancellationToken)).IsTrue();
    }

    /// <summary>
    /// 验证吊销后旧令牌失效，新版本令牌可用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ValidateTokenAsync_AfterRevoke_OldTokenRejected(CancellationToken cancellationToken)
    {
        var tokens = new FurionIdentityTokenService(Secret("gate-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        using var context = CreateContext(9);
        var gate = new FurionIdentityAuthenticationGate(tokens, context, new HostTenant());
        var oldToken = tokens.Issue(5, "a", [], []);

        await Assert.That(await gate.ValidateTokenAsync(oldToken, cancellationToken)).IsNotNull();

        await new FurionIdentityTokenRevoker(context).RevokeAllAsync("5", cancellationToken);

        await Assert.That(await gate.ValidateTokenAsync(oldToken, cancellationToken)).IsNull();
        await Assert.That(await gate.ValidateTokenAsync(tokens.Issue(5, "a", [], [], 1, null), cancellationToken)).IsNotNull();
    }

    /// <summary>
    /// 验证停用用户后既有合法令牌立即被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ValidateTokenAsync_DisabledUser_RejectsToken(CancellationToken cancellationToken)
    {
        var tokens = new FurionIdentityTokenService(Secret("gate-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        using var context = CreateContext(3);
        var gate = new FurionIdentityAuthenticationGate(tokens, context, new HostTenant());
        var token = tokens.Issue(2, "seed2", [], []);

        await Assert.That(await gate.ValidateTokenAsync(token, cancellationToken)).IsNotNull();

        var user = await context.Users.FirstAsync(candidate => candidate.Id == 2, cancellationToken);
        user.IsEnabled = false;
        await context.SaveChangesAsync(cancellationToken);

        await Assert.That(await gate.ValidateTokenAsync(token, cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证租户令牌只在匹配的租户上下文有效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ValidateTokenAsync_TenantMismatch_RejectsToken(CancellationToken cancellationToken)
    {
        var tokens = new FurionIdentityTokenService(Secret("gate-token-signing"), NullLogger<FurionIdentityTokenService>.Instance, issuer: "furion-identity");
        using var context = CreateContext(9);
        var tenantToken = tokens.Issue(9, "furion", [], [], 0, "t1");

        var hostGate = new FurionIdentityAuthenticationGate(tokens, context, new HostTenant());
        await Assert.That(await hostGate.ValidateTokenAsync(tenantToken, cancellationToken)).IsNull();

        var otherTenantGate = new FurionIdentityAuthenticationGate(tokens, context, new HostTenant("t2"));
        await Assert.That(await otherTenantGate.ValidateTokenAsync(tenantToken, cancellationToken)).IsNull();

        var tenantGate = new FurionIdentityAuthenticationGate(tokens, context, new HostTenant("t1"));
        await Assert.That(await tenantGate.ValidateTokenAsync(tenantToken, cancellationToken)).IsNotNull();
    }

    /// <summary>
    /// 宿主域租户上下文
    /// </summary>
    /// <param name="tenantId">租户标识，空表示宿主域</param>
    private sealed class HostTenant(string? tenantId = null) : IFurionTenant
    {
        /// <inheritdoc />
        public FurionTenantIdentity? Current => tenantId is null ? null : new FurionTenantIdentity(tenantId);

        /// <inheritdoc />
        public string? TenantId => tenantId;

        /// <inheritdoc />
        public string? KeyPrefix => tenantId is null ? null : tenantId + "@";

        /// <inheritdoc />
        public string QualifyKey(string key) => KeyPrefix + key;

        /// <inheritdoc />
        public string QualifyPath(string path) => tenantId is null ? path : tenantId + "/" + path;
    }

    /// <summary>
    /// 创建已迁移的内存库上下文并预置用户
    /// </summary>
    /// <param name="seedUserId">预置用户数</param>
    /// <returns>数据库上下文</returns>
    private static FurionIdentityDbContext CreateContext(int seedUserId)
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<FurionIdentityDbContext>().UseSqlite(connection).Options;
        var context = new FurionIdentityDbContext(options);
        context.Database.Migrate();
        for (var id = 1; id <= seedUserId; id++)
        {
            context.Users.Add(new FurionIdentityUser { Id = id, Username = "seed" + id, DisplayName = "seed", PasswordHash = "seed" });
        }
        context.SaveChanges();
        return context;
    }

    /// <summary>
    /// 由种子生成合法的签名密钥
    /// </summary>
    /// <param name="seed">种子文本</param>
    /// <returns>随机字节的 base64 密钥</returns>
    private static string Secret(string seed) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(seed)));
}
