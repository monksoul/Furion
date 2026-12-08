// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.EntityFrameworkCore;
using System.ComponentModel;

namespace Furion.Identity.Data;

/// <summary>
/// 身份域数据库上下文
/// </summary>
/// <remarks>
/// 内部实现类型，不属于插件契约公开面。
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class FurionIdentityDbContext : DbContext
{
    /// <summary>
    /// 用户表
    /// </summary>
    public DbSet<FurionIdentityUser> Users => Set<FurionIdentityUser>();

    /// <summary>
    /// 角色表
    /// </summary>
    public DbSet<FurionIdentityRole> Roles => Set<FurionIdentityRole>();

    /// <summary>
    /// 用户角色关联表
    /// </summary>
    internal DbSet<FurionIdentityUserRole> UserRoles => Set<FurionIdentityUserRole>();

    /// <summary>
    /// 外部身份绑定集合
    /// </summary>
    internal DbSet<FurionIdentityUserLogin> UserLogins => Set<FurionIdentityUserLogin>();

    /// <summary>
    /// 刷新令牌集合
    /// </summary>
    internal DbSet<FurionIdentityRefreshToken> RefreshTokens => Set<FurionIdentityRefreshToken>();

    /// <summary>
    /// 登录审计集合
    /// </summary>
    internal DbSet<FurionIdentityAuthAudit> AuthAudits => Set<FurionIdentityAuthAudit>();

    /// <summary>
    /// 角色权限表
    /// </summary>
    internal DbSet<FurionIdentityRolePermission> RolePermissions => Set<FurionIdentityRolePermission>();

    /// <summary>
    /// 时钟，写入创建时间用
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 构造上下文
    /// </summary>
    /// <param name="options">上下文选项，包含连接串与数据库驱动</param>
    /// <param name="timeProvider">时钟，默认空时用系统时钟</param>
    public FurionIdentityDbContext(DbContextOptions<FurionIdentityDbContext> options, TimeProvider? timeProvider = null) : base(options)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <inheritdoc />
    public override int SaveChanges() => SaveChanges(acceptAllChangesOnSuccess: true);

    /// <inheritdoc />
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampCreatedAt();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <inheritdoc />
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => SaveChangesAsync(acceptAllChangesOnSuccess: true, cancellationToken);

    /// <inheritdoc />
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampCreatedAt();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// 给新实体写入创建时间，并规范化用户名
    /// </summary>
    /// <remarks>
    /// 同一批保存共用一个时刻。
    /// </remarks>
    private void StampCreatedAt()
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;
        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.Entity is FurionIdentityUser trackedUser && entry.State is EntityState.Added or EntityState.Modified)
            {
                trackedUser.NormalizedUsername = NormalizeUsername(trackedUser.Username);
            }

            if (entry.State != EntityState.Added)
            {
                continue;
            }

            switch (entry.Entity)
            {
                case FurionIdentityUser user:
                    user.CreatedAt = now;
                    break;
                case FurionIdentityRole role:
                    role.CreatedAt = now;
                    break;
                case FurionIdentityUserLogin login:
                    login.CreatedAt = now;
                    break;
            }
        }
    }

    /// <summary>
    /// 规范化用户名
    /// </summary>
    /// <param name="username">原始用户名</param>
    /// <returns>去首尾空白并转大写的用户名</returns>
    private static string NormalizeUsername(string username) => username.Trim().ToUpperInvariant();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<FurionIdentityUser>(entity =>
        {
            entity.ToTable("Users");
            entity.HasIndex(user => user.Username).IsUnique();
            entity.HasIndex(user => user.NormalizedUsername).IsUnique();
            entity.Property(user => user.Username).HasMaxLength(64).IsRequired();
            entity.Property(user => user.NormalizedUsername).HasMaxLength(64).IsRequired();
            entity.Property(user => user.PasswordHash).IsRequired();
            entity.Property(user => user.TokenVersion).IsConcurrencyToken();
            entity.Property(user => user.IsEnabled).IsConcurrencyToken();
        });

        modelBuilder.Entity<FurionIdentityRole>(entity =>
        {
            entity.ToTable("Roles");
            entity.HasIndex(role => role.Name).IsUnique();
            entity.Property(role => role.Name).HasMaxLength(64).IsRequired();
        });

        modelBuilder.Entity<FurionIdentityRefreshToken>(entity =>
        {
            entity.ToTable("RefreshTokens");
            entity.HasKey(token => token.Id);
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.HasIndex(token => token.UserId);
            entity.Property(token => token.TokenHash).HasMaxLength(128).IsRequired();
            entity.Property(token => token.TenantId).HasMaxLength(128);
            entity.Property(token => token.ClientFingerprint).HasMaxLength(64);
        });

        modelBuilder.Entity<FurionIdentityAuthAudit>(entity =>
        {
            entity.ToTable("AuthAudits");
            entity.HasKey(entry => entry.Id);
            entity.HasIndex(entry => entry.TimestampUtc);
            entity.Property(entry => entry.ProviderId).HasMaxLength(64).IsRequired();
            entity.Property(entry => entry.Username).HasMaxLength(64).IsRequired();
            entity.Property(entry => entry.TenantId).HasMaxLength(128);
            entity.Property(entry => entry.ClientAddress).HasMaxLength(64);
            entity.Property(entry => entry.Action).HasMaxLength(128);
            entity.Property(entry => entry.TargetType).HasMaxLength(64);
            entity.Property(entry => entry.TargetId).HasMaxLength(128);
        });

        modelBuilder.Entity<FurionIdentityUserLogin>(entity =>
        {
            entity.ToTable("UserLogins");
            entity.HasKey(login => new { login.ProviderId, login.ExternalKey, login.TenantId });
            entity.Property(login => login.ProviderId).HasMaxLength(64).IsRequired();
            entity.Property(login => login.ExternalKey).HasMaxLength(256).IsRequired();
            entity.Property(login => login.TenantId).HasMaxLength(128).IsRequired();
        });

        modelBuilder.Entity<FurionIdentityUserRole>(entity =>
        {
            entity.ToTable("UserRoles");
            entity.HasKey(link => new { link.UserId, link.RoleId, link.TenantId });
            entity.Property(link => link.TenantId).HasMaxLength(128).IsRequired();
        });

        modelBuilder.Entity<FurionIdentityRolePermission>(entity =>
        {
            entity.ToTable("RolePermissions");
            entity.HasKey(link => new { link.RoleId, link.Permission });
            entity.Property(link => link.Permission).HasMaxLength(128).IsRequired();
        });
    }
}
