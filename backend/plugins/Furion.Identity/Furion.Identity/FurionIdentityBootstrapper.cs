// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Furion.Identity;

/// <summary>
/// 身份域启动准备与初始管理员创建
/// </summary>
/// <remarks>
/// 启动时准备数据库并确保初始管理员存在。
/// </remarks>
/// <param name="db">身份域数据库上下文</param>
/// <param name="settings">身份插件内部选项持有者</param>
/// <param name="logger">日志记录器</param>
/// <param name="hasher">口令哈希器</param>
/// <param name="dataPath">插件数据目录</param>
/// <param name="environment">宿主环境</param>
/// <param name="notice">初始管理员凭据记录器，默认空</param>
/// <param name="timeProvider">时钟，默认空表示用系统时钟</param>
internal sealed class FurionIdentityBootstrapper(
    FurionIdentityDbContext db,
    FurionIdentitySettings settings,
    ILogger<FurionIdentityBootstrapper> logger,
    IPasswordHasher<FurionIdentityUser> hasher,
    string dataPath,
    IHostEnvironment environment,
    FurionIdentityInitialAdminNotice? notice = null,
    TimeProvider? timeProvider = null)
{
    /// <summary>
    /// 内置管理员角色名
    /// </summary>
    /// <remarks>
    /// 删除、更新与权限修改受保护。
    /// 租户内不能分配给用户。
    /// </remarks>
    public const string BuiltInAdminRoleName = "admin";

    /// <summary>
    /// 初始管理员用户名
    /// </summary>
    public const string InitialAdminUserName = "furion";

    /// <summary>
    /// 初始管理员凭据文件名
    /// </summary>
    public const string InitialAdminFileName = "initial-admin.json";

    /// <summary>
    /// 生成的初始口令长度，24 个字符
    /// </summary>
    private const int GeneratedPasswordLength = 24;

    /// <summary>
    /// 首次引导与初始化共用的锁文件名
    /// </summary>
    /// <remarks>
    /// 多进程同时启动时通过数据目录的零字节锁文件串行。
    /// </remarks>
    internal const string BootstrapLockFileName = "identity-bootstrap.lock";

    /// <summary>
    /// 等待引导锁的最长时长，60 秒
    /// </summary>
    private static readonly TimeSpan s_bootstrapLockTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// 引导锁重试间隔，100 毫秒
    /// </summary>
    private static readonly TimeSpan s_bootstrapLockRetryInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// 初始管理员凭据文件有效时长，24 小时
    /// </summary>
    private static readonly TimeSpan s_initialAdminCredentialsLifetime = TimeSpan.FromHours(24);

    /// <summary>
    /// 凭据文件序列化选项
    /// </summary>
    private static readonly JsonSerializerOptions s_credentialSerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// 插件选项
    /// </summary>
    private readonly FurionIdentityOptions _options = settings.Value;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    /// <summary>
    /// 准备数据库并创建或校正首个管理员
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="InvalidOperationException">引导锁等待超时或凭据文件不可用时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌已触发或迁移超过 30 秒时抛出</exception>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        await using var bootstrapLock = await AcquireBootstrapLockAsync(cancellationToken).ConfigureAwait(false);

        await BootstrapDatabaseAsync(cancellationToken).ConfigureAwait(false);

        var databaseHasUsers = await db.Users.AsNoTracking().AnyAsync(cancellationToken).ConfigureAwait(false);
        await ReviewCredentialsFileAsync(databaseHasUsers, cancellationToken).ConfigureAwait(false);

        if (databaseHasUsers)
        {
            await RepairAdministratorAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        if (!environment.IsDevelopment() && !_options.SeedInitialAdmin)
        {
            logger.LogWarning(
                "The identity database is empty and the host runs in environment {EnvironmentName}; initial administrator provisioning is skipped. Set SeedInitialAdmin to true once to create the first administrator, then change its password and set it back to false.",
                environment.EnvironmentName);
            return;
        }

        await EnsureInitialAdminAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 获取首次引导的数据目录互斥锁
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>释放时关闭锁文件的句柄</returns>
    /// <exception cref="InvalidOperationException">等待超时仍拿不到锁时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌已触发时抛出</exception>
    private async Task<BootstrapLock> AcquireBootstrapLockAsync(CancellationToken cancellationToken)
    {
        _ = Directory.CreateDirectory(dataPath);
        var path = Path.Combine(dataPath, BootstrapLockFileName);
        var deadline = _timeProvider.GetUtcNow() + s_bootstrapLockTimeout;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var stream = new FileStream(path, new FileStreamOptions
                {
                    Mode = FileMode.OpenOrCreate,
                    Access = FileAccess.ReadWrite,
                    Share = FileShare.None
                });
                return new BootstrapLock(stream);
            }
            catch (Exception exception) when ((exception is IOException or UnauthorizedAccessException) && _timeProvider.GetUtcNow() < deadline)
            {
                _ = exception;
                await Task.Delay(s_bootstrapLockRetryInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException($"Another process is still bootstrapping the identity database; the exclusive bootstrap lock at {path} was not released within {s_bootstrapLockTimeout.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)} seconds.",
                    exception);
            }
        }
    }

    /// <summary>
    /// 确保初始管理员存在
    /// </summary>
    /// <remarks>
    /// 凭据文件缺失时生成随机口令写入文件，存在时按文件内容建号。
    /// 事务回滚后凭据文件保留，下次启动按文件内容建号。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="InvalidOperationException">凭据文件内容非法或无法写入时抛出</exception>
    private async Task EnsureInitialAdminAsync(CancellationToken cancellationToken)
    {
        var path = Path.Combine(dataPath, InitialAdminFileName);
        var generated = !File.Exists(path);
        var credentials = generated ? new InitialAdminCredentials(InitialAdminUserName, GeneratePassword(), _timeProvider.GetUtcNow()) : ReadCredentials(path);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var adminRole = await EnsureAdminRoleAsync(db, cancellationToken).ConfigureAwait(false);
            var user = new FurionIdentityUser
            {
                Username = credentials.Username,
                DisplayName = "Administrator",
                Email = "furion@furion.net",
                IsEnabled = true,
                MustChangePassword = true
            };
            user.PasswordHash = hasher.HashPassword(user, credentials.Password);
            db.Users.Add(user);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            db.UserRoles.Add(new FurionIdentityUserRole { UserId = user.Id, RoleId = adminRole.Id });
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            if (generated)
            {
                PersistCredentials(path, credentials);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }

        if (generated)
        {
            notice?.Record(credentials.Username, path);
            logger.LogWarning(
                "Initial administrator created for the identity plugin: user={UserName} (credentials stored at {Path}). Change this password after the first sign-in.",
                credentials.Username,
                path);
            return;
        }

        logger.LogInformation("Initial administrator {UserName} was recreated from the credentials file {Path}.", credentials.Username, path);
    }

    /// <summary>
    /// 创建或启用管理员账号
    /// </summary>
    /// <remarks>
    /// 已有启用的管理员时直接返回。
    /// 有凭据文件时按文件内容建号并同步口令散列，没有时生成新口令。
    /// 非开发环境未把 <see cref="FurionIdentityOptions.SeedInitialAdmin" /> 设为真时不建号，只记错误并返回。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="InvalidOperationException">凭据文件内容非法或无法写入时抛出</exception>
    private async Task RepairAdministratorAsync(CancellationToken cancellationToken)
    {
        var administratorExists = await (from link in db.UserRoles
                                         join role in db.Roles on link.RoleId equals role.Id
                                         join user in db.Users on link.UserId equals user.Id
                                         where role.Name == BuiltInAdminRoleName && user.IsEnabled
                                         select link.UserId)
            .AnyAsync(cancellationToken)
            .ConfigureAwait(false);
        if (administratorExists)
        {
            logger.LogDebug("The identity database contains users and an enabled administrator; the repair pass has nothing to do.");
            return;
        }

        logger.LogWarning(
            "The identity database contains users but no enabled administrator; the initial administrator provisioning pass repairs the missing administrator now.");

        var path = Path.Combine(dataPath, InitialAdminFileName);
        if (!environment.IsDevelopment() && !_options.SeedInitialAdmin)
        {
            logger.LogError(
                "The identity database contains users but no enabled administrator; automatic administrator repair is disabled in environment {EnvironmentName}. Set SeedInitialAdmin to true once to repair the administrator, then set it back to false.",
                environment.EnvironmentName);
            return;
        }

        var generated = !File.Exists(path);
        var credentials = generated ? new InitialAdminCredentials(InitialAdminUserName, GeneratePassword(), _timeProvider.GetUtcNow()) : ReadCredentials(path);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var adminRole = await EnsureAdminRoleAsync(db, cancellationToken).ConfigureAwait(false);
            var normalizedUserName = credentials.Username.Trim().ToUpperInvariant();
            var user = await db.Users.FirstOrDefaultAsync(candidate => candidate.NormalizedUsername == normalizedUserName, cancellationToken).ConfigureAwait(false);
            if (user is null)
            {
                user = new FurionIdentityUser
                {
                    Username = credentials.Username,
                    DisplayName = "Administrator",
                    Email = "furion@furion.net",
                    IsEnabled = true,
                    MustChangePassword = true
                };
                user.PasswordHash = hasher.HashPassword(user, credentials.Password);
                db.Users.Add(user);
            }
            else
            {
                user.IsEnabled = true;
                user.MustChangePassword = true;
                if (hasher.VerifyHashedPassword(user, user.PasswordHash ?? string.Empty, credentials.Password) == PasswordVerificationResult.Failed)
                {
                    user.PasswordHash = hasher.HashPassword(user, credentials.Password);
                }
            }

            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            if (!await db.UserRoles.AnyAsync(link => link.UserId == user.Id && link.RoleId == adminRole.Id, cancellationToken).ConfigureAwait(false))
            {
                db.UserRoles.Add(new FurionIdentityUserRole { UserId = user.Id, RoleId = adminRole.Id });
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }

            if (generated)
            {
                PersistCredentials(path, credentials);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }

        if (generated)
        {
            notice?.Record(credentials.Username, path);
            logger.LogWarning(
                "The repaired initial administrator credentials were written to {Path}. Change the password after the first sign-in.",
                path);
            return;
        }

        logger.LogInformation("The repaired initial administrator {UserName} uses the existing credentials file {Path}.", credentials.Username, path);
    }

    /// <summary>
    /// 检查初始管理员凭据文件是否失效
    /// </summary>
    /// <remarks>
    /// 文件不存在时不做处理。
    /// 库内已有用户时，文件口令与账号散列不符按退役删除，超过 24 小时按轮换处理。
    /// 库内没有用户时按文件生成时间决定是否轮换，旧文件按最后写入时间判定。
    /// </remarks>
    /// <param name="databaseHasUsers">库内是否已有用户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="InvalidOperationException">凭据文件无法读取或写入时抛出</exception>
    private async Task ReviewCredentialsFileAsync(bool databaseHasUsers, CancellationToken cancellationToken)
    {
        var path = Path.Combine(dataPath, InitialAdminFileName);
        if (!File.Exists(path))
        {
            return;
        }

        InitialAdminCredentials credentials;
        try
        {
            credentials = ReadCredentials(path);
        }
        catch (InvalidOperationException) when (databaseHasUsers)
        {
            RetireCredentials(path, "the credentials file cannot be parsed and the database already contains users");
            return;
        }

        var createdAtUtc = credentials.CreatedAtUtc == default ? File.GetLastWriteTimeUtc(path) : credentials.CreatedAtUtc;
        var expired = _timeProvider.GetUtcNow() - createdAtUtc >= s_initialAdminCredentialsLifetime;

        if (!databaseHasUsers)
        {
            if (expired)
            {
                await RotateCredentialsAsync(path, credentials.Username, null, cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        var normalizedUserName = credentials.Username.Trim().ToUpperInvariant();
        var user = await db.Users
            .FirstOrDefaultAsync(candidate => candidate.NormalizedUsername == normalizedUserName, cancellationToken)
            .ConfigureAwait(false);
        if (user is null || user.PasswordHash is not { Length: > 0 } passwordHash)
        {
            RetireCredentials(path, "the credentials file does not belong to an existing account");
            return;
        }

        if (hasher.VerifyHashedPassword(user, passwordHash, credentials.Password) == PasswordVerificationResult.Failed)
        {
            RetireCredentials(path, "the stored password is no longer the account password");
            return;
        }

        if (expired)
        {
            await RotateCredentialsAsync(path, credentials.Username, user, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 轮换初始管理员口令并重写凭据文件
    /// </summary>
    /// <remarks>
    /// 账号已存在时更新口令散列、递增令牌版本并吊销已签发的访问与刷新令牌。
    /// 账号尚未创建时只重写文件，建号流程按新口令散列。
    /// </remarks>
    /// <param name="path">凭据文件路径</param>
    /// <param name="userName">用户名</param>
    /// <param name="user">需要同步散列的用户，为空表示账号尚未创建</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="InvalidOperationException">凭据文件无法写入时抛出</exception>
    private async Task RotateCredentialsAsync(string path, string userName, FurionIdentityUser? user, CancellationToken cancellationToken)
    {
        var rotated = new InitialAdminCredentials(userName, GeneratePassword(), _timeProvider.GetUtcNow());
        if (user is not null)
        {
            user.PasswordHash = hasher.HashPassword(user, rotated.Password);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            await FurionIdentityTokenRevocation.RevokeAsync(
                db,
                [user.Id],
                _timeProvider,
                new EntityFrameworkAuthAuditStore(db),
                clientAddress: null,
                logger: logger,
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        PersistCredentials(path, rotated);
        notice?.Record(rotated.Username, path);
        logger.LogWarning(
            "The identity initial administrator credentials at {Path} were unused for more than 24 hours; a new password was generated and written to the file. Previously issued tokens were revoked and the previous password is no longer valid. Change the new password after the first sign-in.",
            path);
    }

    /// <summary>
    /// 删除已失效的初始管理员凭据文件
    /// </summary>
    /// <remarks>
    /// 删除失败只记警告，明文口令仍留在磁盘。
    /// </remarks>
    /// <param name="path">凭据文件路径</param>
    /// <param name="reason">失效原因</param>
    private void RetireCredentials(string path, string reason)
    {
        try
        {
            File.Delete(path);
            logger.LogInformation("The stale identity initial administrator credentials at {Path} were removed because {Reason}.", path, reason);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(
                exception,
                "The stale identity initial administrator credentials at {Path} could not be deleted because {Reason}; the plaintext password remains on disk. Delete the file manually after the first sign-in.",
                path,
                reason);
        }
    }

    /// <summary>
    /// 读取已存在的凭据文件
    /// </summary>
    /// <param name="path">文件路径</param>
    /// <returns>凭据</returns>
    /// <exception cref="InvalidOperationException">凭据文件无法读取、解析或内容不完整时抛出</exception>
    private static InitialAdminCredentials ReadCredentials(string path)
    {
        try
        {
            var credentials = JsonSerializer.Deserialize<InitialAdminCredentials>(File.ReadAllText(path), new JsonSerializerOptions(JsonSerializerDefaults.Web));
            if (credentials is not null && !string.IsNullOrWhiteSpace(credentials.Username) && credentials.Password is { Length: >= 8 })
            {
                return credentials;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            throw new InvalidOperationException(
                $"The identity initial administrator credentials at {path} cannot be read or parsed; delete the file to generate a new administrator.",
                exception);
        }

        throw new InvalidOperationException(
            $"The identity initial administrator credentials at {path} are incomplete; delete the file to generate a new administrator.");
    }

    /// <summary>
    /// 原子写入凭据并收紧文件访问
    /// </summary>
    /// <remarks>
    /// Windows 用文件 ACL 收紧到当前账号、SYSTEM 与管理员组。
    /// 其他平台收紧为属主读写。
    /// 写入或收紧失败时删除临时文件并抛出异常。
    /// </remarks>
    /// <param name="path">文件路径</param>
    /// <param name="credentials">凭据</param>
    /// <exception cref="InvalidOperationException">目录不可写或无法收紧访问时抛出</exception>
    private static void PersistCredentials(string path, InitialAdminCredentials credentials)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            _ = Directory.CreateDirectory(directory);
        }

        var temporary = path + ".tmp";
        try
        {
            var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.None };
            using (var stream = new FileStream(temporary, options))
            {
                JsonSerializer.Serialize(stream, credentials, s_credentialSerializerOptions);
            }

            FurionIdentitySigningSecretStore.SensitiveFileAccess.Restrict(temporary);
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
                _ = cleanup;
            }

            throw new InvalidOperationException($"Failed to persist the identity initial administrator credentials at {path}; make the plugin data directory writable and allow restricting the file access to the current account.", exception);
        }
    }

    /// <summary>
    /// 生成随机初始口令
    /// </summary>
    /// <returns>由字母、数字与符号组成的随机口令</returns>
    private static string GeneratePassword()
    {
        const string alphabet = "abcdefghijkmnopqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789!@#$%^&*-_+=";
        var buffer = new char[GeneratedPasswordLength];
        for (var index = 0; index < buffer.Length; index++)
        {
            buffer[index] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
        }

        return new string(buffer);
    }

    /// <summary>
    /// 确保内置管理员角色存在并只持有通配权限
    /// </summary>
    /// <param name="db">数据库上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>管理员角色实体</returns>
    internal static async Task<FurionIdentityRole> EnsureAdminRoleAsync(FurionIdentityDbContext db, CancellationToken cancellationToken)
    {
        var adminRole = await db.Roles.AsNoTracking().FirstOrDefaultAsync(role => role.Name == BuiltInAdminRoleName, cancellationToken).ConfigureAwait(false);
        if (adminRole is null)
        {
            adminRole = new FurionIdentityRole { Name = BuiltInAdminRoleName, Description = "Built-in administrator" };
            db.Roles.Add(adminRole);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        const string wildcard = FurionIdentityAuthenticationGate.WildcardPermission;
        var existingPermissions = await db.RolePermissions
            .Where(link => link.RoleId == adminRole.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var stalePermissions = existingPermissions.Where(link => link.Permission != wildcard).ToList();
        if (stalePermissions.Count > 0)
        {
            db.RolePermissions.RemoveRange(stalePermissions);
        }

        if (existingPermissions.All(link => link.Permission != wildcard))
        {
            db.RolePermissions.Add(new FurionIdentityRolePermission { RoleId = adminRole.Id, Permission = wildcard });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return adminRole;
    }

    /// <summary>
    /// 准备数据库并按配置执行迁移
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="OperationCanceledException">取消令牌已触发或迁移超过 30 秒时抛出</exception>
    private async Task BootstrapDatabaseAsync(CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", cancellationToken).ConfigureAwait(false);

        if (!_options.AutoMigrate)
        {
            RestrictDatabaseFiles();
            return;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            await db.Database.MigrateAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError("Identity database migration exceeded the 30 second limit and the plugin will enter the Failed state. Check the database path and disk health, then retry.");
            throw;
        }
        catch (Exception error)
        {
            logger.LogError(error, "Identity database migration failed and the plugin will enter the Failed state. The database file was most likely created by a different build or migration set. Back up and delete the database file so migrations can rebuild it, or point ConnectionString at a fresh database.");
            throw;
        }

        RestrictDatabaseFiles();
    }

    /// <summary>
    /// 收紧数据库文件与旁路文件访问
    /// </summary>
    private void RestrictDatabaseFiles()
    {
        if (db.Database.GetConnectionString() is { } connectionString && !string.IsNullOrWhiteSpace(connectionString))
        {
            FurionIdentitySqliteDatabase.RestrictDatabaseFiles(connectionString);
        }
    }

    /// <summary>
    /// 引导期数据目录互斥锁句柄
    /// </summary>
    /// <remarks>
    /// 释放时关闭锁文件，文件保留在数据目录。
    /// </remarks>
    /// <param name="stream">独占打开的锁文件</param>
    private sealed class BootstrapLock(FileStream stream) : IAsyncDisposable
    {
        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            stream.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>
    /// 初始管理员凭据
    /// </summary>
    /// <param name="Username">用户名</param>
    /// <param name="Password">口令</param>
    /// <param name="CreatedAtUtc">生成时间，默认空，为空时按文件最后写入时间判定</param>
    private sealed record InitialAdminCredentials(string Username, string Password, DateTimeOffset CreatedAtUtc = default);
}
