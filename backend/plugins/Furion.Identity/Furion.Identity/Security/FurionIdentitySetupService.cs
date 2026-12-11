// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Furion.Identity.Security;

/// <summary>
/// 首次管理员初始化
/// </summary>
/// <remarks>
/// 身份库没有任何用户时生成初始化令牌，令牌保存在插件数据目录。
/// </remarks>
/// <param name="db">身份数据库上下文</param>
/// <param name="accounts">用户账号管理写入口</param>
/// <param name="roles">用户角色存储</param>
/// <param name="dataPath">插件数据目录</param>
/// <param name="logger">日志记录器</param>
/// <param name="timeProvider">时钟，默认空时用系统时钟</param>
/// <param name="audit">登录审计存储，默认空时不写审计</param>
/// <param name="httpContextAccessor">HTTP 上下文访问器，默认空时取不到客户端地址</param>
public sealed class FurionIdentitySetupService(
    FurionIdentityDbContext db,
    FurionIdentityAccountService accounts,
    IFurionRoleStore roles,
    string dataPath,
    ILogger<FurionIdentitySetupService> logger,
    TimeProvider? timeProvider = null,
    IFurionAuthAuditStore? audit = null,
    IHttpContextAccessor? httpContextAccessor = null)
{
    /// <summary>
    /// 初始化令牌文件名
    /// </summary>
    internal const string SetupTokenFileName = "setup-token.json";

    /// <summary>
    /// 初始化令牌有效时长，24 小时
    /// </summary>
    private static readonly TimeSpan s_tokenLifetime = TimeSpan.FromHours(24);

    /// <summary>
    /// 初始化锁等待时长，10 秒
    /// </summary>
    private static readonly TimeSpan s_setupLockTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// 初始化锁重试间隔，100 毫秒
    /// </summary>
    private static readonly TimeSpan s_setupLockRetryInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// 令牌文件序列化选项
    /// </summary>
    private static readonly JsonSerializerOptions s_tokenSerializerOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /// <summary>
    /// 读取初始化状态
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>初始化状态</returns>
    internal async Task<FurionIdentitySetupStatusResult> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var initialized = await db.Users.AsNoTracking().AnyAsync(cancellationToken).ConfigureAwait(false);
        if (initialized)
        {
            DeleteTokenFile();
            return new FurionIdentitySetupStatusResult(true, false, false);
        }

        var token = await EnsureTokenAsync(cancellationToken).ConfigureAwait(false);
        return new FurionIdentitySetupStatusResult(false, true, token is not null);
    }

    /// <summary>
    /// 初始化第一个管理员
    /// </summary>
    /// <param name="token">初始化令牌</param>
    /// <param name="username">管理员用户名</param>
    /// <param name="displayName">管理员显示名，空时使用用户名</param>
    /// <param name="password">管理员口令</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新管理员标识与用户名</returns>
    /// <exception cref="FurionIdentityException">初始化被占用、令牌无效、已有用户或输入校验失败时抛出</exception>
    internal async Task<FurionIdentitySetupResult> InitializeAsync(
        string token,
        string username,
        string displayName,
        string password,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 512)
        {
            throw FurionIdentityException.SetupTokenInvalid();
        }

        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
        {
            throw FurionIdentityException.UserValidationFailed("The username and password are required.");
        }

        if (!FurionIdentityUsernamePolicy.IsValid(username))
        {
            throw FurionIdentityException.UserValidationFailed(
                $"The username must be {FurionIdentityUsernamePolicy.MinimumLength} to {FurionIdentityUsernamePolicy.MaximumLength} characters, start with a letter, and contain only letters, digits, dots, underscores, and hyphens.");
        }

        await using var lease = await AcquireLockAsync(cancellationToken).ConfigureAwait(false);
        if (await db.Users.AsNoTracking().AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            throw FurionIdentityException.SetupCompleted();
        }

        var stored = await ReadTokenAsync(cancellationToken).ConfigureAwait(false);
        if (stored is null || IsExpired(stored))
        {
            throw FurionIdentityException.SetupTokenInvalid();
        }

        if (!FixedTimeEquals(stored.Token, token))
        {
            throw FurionIdentityException.SetupTokenInvalid();
        }

        var normalizedDisplayName = string.IsNullOrWhiteSpace(displayName) ? username.Trim() : displayName.Trim();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        int userId;
        try
        {
            _ = await FurionIdentityBootstrapper.EnsureAdminRoleAsync(db, cancellationToken).ConfigureAwait(false);
            userId = await accounts.CreateAsync(username.Trim(), normalizedDisplayName, null, password, null, cancellationToken).ConfigureAwait(false);
            await roles.AssignRolesAsync(userId, string.Empty, [FurionIdentityBootstrapper.BuiltInAdminRoleName], cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }

        DeleteTokenFile();
        await TryRecordAuditAsync(username.Trim(), userId, cancellationToken).ConfigureAwait(false);
        logger.LogWarning("The first identity administrator {UserName} was created through interactive setup.", username.Trim());
        return new FurionIdentitySetupResult(userId, username.Trim());
    }

    /// <summary>
    /// 确保初始化令牌存在
    /// </summary>
    /// <remarks>
    /// 令牌生成在初始化锁内执行，并发读状态只写一枚令牌。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>可用的初始化令牌，写入失败时为空</returns>
    private async Task<string?> EnsureTokenAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var lease = await AcquireLockAsync(cancellationToken).ConfigureAwait(false);
            var stored = await ReadTokenAsync(cancellationToken).ConfigureAwait(false);
            if (stored is not null && !IsExpired(stored))
            {
                return stored.Token;
            }

            var token = GenerateToken();
            var document = new SetupTokenDocument(token, (timeProvider ?? TimeProvider.System).GetUtcNow());
            WriteTokenFile(document);
            logger.LogWarning("Interactive identity setup is available; read the token from {Path} on the host.", TokenPath());
            return token;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or FurionIdentityException)
        {
            logger.LogWarning(exception, "The interactive identity setup token could not be written to {Path}.", TokenPath());
            return null;
        }
    }

    /// <summary>
    /// 读取有效令牌
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>令牌文档，不存在或不可读时为空</returns>
    private async Task<SetupTokenDocument?> ReadTokenAsync(CancellationToken cancellationToken)
    {
        var path = TokenPath();
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            await using var stream = new FileStream(path, new FileStreamOptions { Mode = FileMode.Open, Access = FileAccess.Read, Share = FileShare.Read });
            var document = await JsonSerializer.DeserializeAsync<SetupTokenDocument>(stream, s_tokenSerializerOptions, cancellationToken).ConfigureAwait(false);
            return document is null || string.IsNullOrWhiteSpace(document.Token) ? null : document;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning(exception, "The identity setup token at {Path} could not be read.", path);
            return null;
        }
    }

    /// <summary>
    /// 判断令牌是否过期
    /// </summary>
    /// <param name="document">令牌文档</param>
    /// <returns>过期返回真</returns>
    private bool IsExpired(SetupTokenDocument document) =>
        (timeProvider ?? TimeProvider.System).GetUtcNow() - document.CreatedAtUtc >= s_tokenLifetime;

    /// <summary>
    /// 写入令牌并收紧文件访问
    /// </summary>
    /// <param name="document">令牌文档</param>
    /// <exception cref="IOException">写入令牌失败时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">文件没有写入权限时抛出</exception>
    /// <exception cref="InvalidOperationException">无法收紧文件访问时抛出</exception>
    private void WriteTokenFile(SetupTokenDocument document)
    {
        var path = TokenPath();
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            _ = Directory.CreateDirectory(directory);
        }

        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.None }))
            {
                JsonSerializer.Serialize(stream, document, s_tokenSerializerOptions);
            }

            FurionIdentitySigningSecretStore.SensitiveFileAccess.Restrict(temporary);
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            TryDelete(temporary);
            throw;
        }
    }

    /// <summary>
    /// 删除初始化令牌
    /// </summary>
    private void DeleteTokenFile()
    {
        TryDelete(TokenPath());
    }

    /// <summary>
    /// 取初始化令牌文件路径
    /// </summary>
    /// <returns>令牌文件路径</returns>
    private string TokenPath() => Path.Combine(dataPath, SetupTokenFileName);

    /// <summary>
    /// 尝试删除文件
    /// </summary>
    /// <param name="path">文件路径</param>
    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _ = exception;
        }
    }

    /// <summary>
    /// 获取初始化锁
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>锁句柄</returns>
    /// <exception cref="FurionIdentityException">等待超时仍拿不到锁时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    private async Task<SetupLock> AcquireLockAsync(CancellationToken cancellationToken)
    {
        _ = Directory.CreateDirectory(dataPath);
        var path = Path.Combine(dataPath, FurionIdentityBootstrapper.BootstrapLockFileName);
        var deadline = DateTimeOffset.UtcNow + s_setupLockTimeout;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var stream = new FileStream(path, new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.ReadWrite, Share = FileShare.None });
                return new SetupLock(stream);
            }
            catch (Exception exception) when ((exception is IOException or UnauthorizedAccessException) && DateTimeOffset.UtcNow < deadline)
            {
                _ = exception;
                await Task.Delay(s_setupLockRetryInterval, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _ = exception;
                throw FurionIdentityException.SetupConcurrent();
            }
        }
    }

    /// <summary>
    /// 写入初始化成功审计
    /// </summary>
    /// <param name="username">管理员用户名</param>
    /// <param name="userId">管理员标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task TryRecordAuditAsync(string username, int userId, CancellationToken cancellationToken)
    {
        if (audit is null)
        {
            return;
        }

        var entry = new FurionAuthAuditEntry(
            (timeProvider ?? TimeProvider.System).GetUtcNow(),
            FurionIdentityProviders.Local,
            username,
            userId,
            null,
            FurionAuthAuditOutcome.Succeeded,
            httpContextAccessor?.HttpContext?.Connection.RemoteIpAddress?.ToString());
        await FurionIdentityAudit.TryRecordAsync(audit, entry, logger, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 生成随机初始化令牌
    /// </summary>
    /// <returns>URL 安全的随机令牌</returns>
    private static string GenerateToken()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }

    /// <summary>
    /// 比较两个令牌
    /// </summary>
    /// <param name="stored">存储的令牌</param>
    /// <param name="provided">请求的令牌</param>
    /// <returns>相同返回真</returns>
    private static bool FixedTimeEquals(string stored, string provided) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(stored), Encoding.UTF8.GetBytes(provided));

    /// <summary>
    /// 初始化令牌文档
    /// </summary>
    /// <param name="Token">令牌</param>
    /// <param name="CreatedAtUtc">创建时刻</param>
    private sealed record SetupTokenDocument(string Token, DateTimeOffset CreatedAtUtc);

    /// <summary>
    /// 初始化锁句柄
    /// </summary>
    /// <remarks>
    /// 释放时关闭锁文件，文件保留在数据目录。
    /// </remarks>
    /// <param name="stream">锁文件流</param>
    private sealed class SetupLock(FileStream stream) : IAsyncDisposable
    {
        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            stream.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

/// <summary>
/// 首次管理员初始化状态
/// </summary>
/// <param name="Initialized">身份库已有用户时为真</param>
/// <param name="SetupRequired">需要初始化时为真</param>
/// <param name="SetupAvailable">初始化令牌可用时为真</param>
internal sealed record FurionIdentitySetupStatusResult(bool Initialized, bool SetupRequired, bool SetupAvailable);

/// <summary>
/// 首次管理员初始化结果
/// </summary>
/// <param name="UserId">管理员标识</param>
/// <param name="Username">管理员用户名</param>
internal sealed record FurionIdentitySetupResult(int UserId, string Username);
