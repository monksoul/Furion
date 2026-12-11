// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace Furion.Identity.Security;

/// <summary>
/// 令牌签名密钥的解析与持久化
/// </summary>
/// <remarks>
/// 显式配置优先，未配置且文件不存在时生成 32 个随机字节并持久化。
/// 重启后继续使用同一密钥，换密钥后旧令牌失效。
/// 共享冲突时先按 2 秒窗口重试，仍失败则抛错，不静默重建。
/// </remarks>
internal static class FurionIdentitySigningSecretStore
{
    /// <summary>
    /// 持久化文件名
    /// </summary>
    public const string FileName = "signing-secret";

    /// <summary>
    /// 密钥最少字节数
    /// </summary>
    public const int MinimumSecretBytes = 32;

    /// <summary>
    /// 加密信封前缀
    /// </summary>
    private const string ProtectedPrefix = "v1:";

    /// <summary>
    /// 数据保护应用名
    /// </summary>
    private const string ProtectionApplicationName = "Furion.Identity.SigningSecret";

    /// <summary>
    /// 数据保护用途
    /// </summary>
    private const string ProtectionPurpose = "Furion.Identity.SigningSecret.v1";

    /// <summary>
    /// 数据保护密钥环目录名
    /// </summary>
    private const string KeyRingDirectoryName = "dp-keys";

    /// <summary>
    /// 读取密钥的共享冲突重试窗口，2 秒
    /// </summary>
    private static readonly TimeSpan s_readRetryWindow = TimeSpan.FromSeconds(2);

    /// <summary>
    /// 首次落盘的进程内同步锁
    /// </summary>
    /// <remarks>
    /// 同进程并发调用只生成一份临时文件。
    /// </remarks>
    private static readonly Lock s_firstPersistSync = new();

    /// <summary>
    /// 解析令牌签名密钥
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="dataPath">插件数据目录</param>
    /// <param name="configured">显式配置的密钥，空表示未配置</param>
    /// <param name="logger">日志记录器，空时不记日志</param>
    /// <returns>可用的签名密钥</returns>
    /// <exception cref="ArgumentNullException">插件标识或数据目录为 null 时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或数据目录为空或只含空白时抛出</exception>
    /// <exception cref="InvalidOperationException">持久化文件内容非法、不可读或无法写入时抛出</exception>
    public static string Resolve(string pluginId, string dataPath, string? configured, ILogger? logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(dataPath);

        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        var path = Path.Combine(dataPath, FileName);
        if (File.Exists(path))
        {
            var stored = ReadExisting(path, dataPath);
            logger?.LogDebug("Using the stored identity signing secret at {Path} for plugin {PluginId}.", path, pluginId);
            return stored;
        }

        string secret;
        string effective;
        lock (s_firstPersistSync)
        {
            if (File.Exists(path))
            {
                return ReadExisting(path, dataPath);
            }

            secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(MinimumSecretBytes));
            effective = Persist(path, dataPath, secret);
        }
        if (string.Equals(effective, secret, StringComparison.Ordinal))
        {
            logger?.LogInformation(
                "Generated a signing secret for plugin {PluginId} and stored it at {Path}. Keep this file with the host data directory.",
                pluginId,
                path);
        }
        else
        {
            logger?.LogInformation(
                "Adopted the signing secret concurrently created at {Path} for plugin {PluginId}.",
                path,
                pluginId);
        }

        return effective;
    }

    /// <summary>
    /// 读取已存在的密钥文件
    /// </summary>
    /// <param name="path">文件路径</param>
    /// <param name="dataPath">插件数据目录</param>
    /// <returns>密钥文本</returns>
    /// <exception cref="InvalidOperationException">密钥文件不可读或内容非法时抛出</exception>
    private static string ReadExisting(string path, string dataPath)
    {
        string stored;
        try
        {
            stored = ReadAllTextWithRetry(path).Trim();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                $"The identity signing secret at {path} cannot be read; make it readable or delete it to regenerate.",
                exception);
        }

        if (!stored.StartsWith(ProtectedPrefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"The identity signing secret at {path} is not in the protected envelope format; delete the file to regenerate it.");
        }

        string secret;
        try
        {
            secret = Decrypt(dataPath, path, stored[ProtectedPrefix.Length..]);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            throw new InvalidOperationException(
                $"The identity signing secret at {path} cannot be decrypted; delete the file to regenerate it.",
                exception);
        }

        var buffer = new byte[secret.Length];
        if (!Convert.TryFromBase64String(secret, buffer, out var written) || written < MinimumSecretBytes)
        {
            throw new InvalidOperationException(
                $"The identity signing secret at {path} is not the base64 encoding of at least {MinimumSecretBytes} random bytes; delete the file to regenerate it.");
        }

        return secret;
    }

    /// <summary>
    /// 加密密钥文本
    /// </summary>
    /// <param name="dataPath">插件数据目录</param>
    /// <param name="secret">密钥文本</param>
    /// <returns>带前缀的加密信封</returns>
    private static string Encrypt(string dataPath, string secret)
    {
        using var provider = CreateProtectionProvider(dataPath);
        var protector = provider.GetRequiredService<IDataProtectionProvider>().CreateProtector(ProtectionPurpose);
        return ProtectedPrefix + protector.Protect(secret);
    }

    /// <summary>
    /// 解密密钥文本
    /// </summary>
    /// <param name="dataPath">插件数据目录</param>
    /// <param name="path">密钥文件路径</param>
    /// <param name="payload">加密信封内容</param>
    /// <returns>密钥文本</returns>
    /// <exception cref="CryptographicException">信封无法解开时抛出</exception>
    private static string Decrypt(string dataPath, string path, string payload)
    {
        using var provider = CreateProtectionProvider(dataPath);
        var protector = provider.GetRequiredService<IDataProtectionProvider>().CreateProtector(ProtectionPurpose);
        try
        {
            return protector.Unprotect(payload);
        }
        catch (CryptographicException exception)
        {
            throw new CryptographicException($"The identity signing secret at {path} cannot be decrypted.", exception);
        }
    }

    /// <summary>
    /// 按插件数据目录创建数据保护提供器
    /// </summary>
    /// <param name="dataPath">插件数据目录</param>
    /// <returns>数据保护提供器</returns>
    private static ServiceProvider CreateProtectionProvider(string dataPath)
    {
        var keyRingDirectory = Path.Combine(dataPath, KeyRingDirectoryName);
        _ = Directory.CreateDirectory(keyRingDirectory);
        SensitiveFileAccess.EnsureRestrictedDirectory(keyRingDirectory);

        var services = new ServiceCollection();
        _ = services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(keyRingDirectory))
            .SetApplicationName(ProtectionApplicationName);
        return services.BuildServiceProvider();
    }

    /// <summary>
    /// 共享冲突时在窗口内重试的文本读取
    /// </summary>
    /// <remarks>
    /// 只重试共享冲突，其他读取失败立即抛出。
    /// 窗口耗尽后抛出最后一次共享冲突异常。
    /// </remarks>
    /// <param name="path">文件路径</param>
    /// <returns>文件文本</returns>
    /// <exception cref="IOException">共享冲突重试耗尽或其他读取失败时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">文件没有读取权限时抛出</exception>
    private static string ReadAllTextWithRetry(string path)
    {
        var stopwatch = Stopwatch.StartNew();
        var spinner = new SpinWait();
        while (true)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                return reader.ReadToEnd();
            }
            catch (IOException exception) when (stopwatch.Elapsed < s_readRetryWindow && IsSharingViolation(exception))
            {
                spinner.SpinOnce(sleep1Threshold: 20);
            }
        }
    }

    /// <summary>
    /// 判断异常是否为 Windows 的共享冲突
    /// </summary>
    /// <param name="exception">文件读取异常</param>
    /// <returns>共享冲突返回真</returns>
    private static bool IsSharingViolation(IOException exception) =>
        (exception.HResult & 0xFFFF) is 32 or 33;

    /// <summary>
    /// 独占写入密钥并收紧文件权限
    /// </summary>
    /// <remarks>
    /// 目标文件已存在时不覆盖，返回已落盘的密钥。
    /// </remarks>
    /// <param name="path">文件路径</param>
    /// <param name="dataPath">插件数据目录</param>
    /// <param name="secret">本次生成的密钥</param>
    /// <returns>实际生效的密钥</returns>
    /// <exception cref="InvalidOperationException">无法写入、收紧权限或读取既有密钥时抛出</exception>
    private static string Persist(string path, string dataPath, string secret)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            _ = Directory.CreateDirectory(directory);
        }

        var temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        var moved = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream))
            {
                writer.Write(Encrypt(dataPath, secret));
                writer.Flush();
                stream.Flush(flushToDisk: true);
            }

            SensitiveFileAccess.Restrict(temporary);
            try
            {
                File.Move(temporary, path, overwrite: false);
                moved = true;
                return secret;
            }
            catch (IOException) when (File.Exists(path))
            {
                return ReadExisting(path, dataPath);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            if (File.Exists(path))
            {
                return ReadExisting(path, dataPath);
            }

            throw new InvalidOperationException(
                $"Failed to persist the identity signing secret at {path}; make the plugin data directory writable and allow restricting the file access to the current account.",
                exception);
        }
        finally
        {
            if (!moved)
            {
                TryDelete(temporary);
            }
        }
    }

    /// <summary>
    /// 删除临时文件，失败时忽略
    /// </summary>
    /// <param name="path">临时文件路径</param>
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
    /// 敏感文件的访问权限
    /// </summary>
    /// <remarks>
    /// Windows 断开继承，只保留当前账号、SYSTEM 与管理员组的完全控制。
    /// 其他平台收紧为属主读写，权限模式 0600。
    /// </remarks>
    internal static class SensitiveFileAccess
    {
        /// <summary>
        /// 收紧文件访问
        /// </summary>
        /// <param name="path">文件路径</param>
        /// <exception cref="ArgumentNullException">文件路径为 null 时抛出</exception>
        /// <exception cref="ArgumentException">文件路径为空或只含空白时抛出</exception>
        /// <exception cref="InvalidOperationException">Windows 身份无安全标识符时抛出</exception>
        public static void Restrict(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                return;
            }

            RestrictWindowsAccess(path);
        }

        /// <summary>
        /// 确保文件存在并收紧访问权限
        /// </summary>
        /// <param name="path">文件路径</param>
        /// <exception cref="ArgumentNullException">文件路径为 null 时抛出</exception>
        /// <exception cref="ArgumentException">文件路径为空或只含空白时抛出</exception>
        public static void EnsureRestricted(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            if (!File.Exists(path))
            {
                using (File.Create(path))
                {
                }
            }

            Restrict(path);
        }

        /// <summary>
        /// 确保目录存在并收紧访问权限
        /// </summary>
        /// <param name="path">目录路径</param>
        /// <exception cref="ArgumentNullException">目录路径为 null 时抛出</exception>
        /// <exception cref="ArgumentException">目录路径为空或只含空白时抛出</exception>
        public static void EnsureRestrictedDirectory(string path)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            if (!Directory.Exists(path))
            {
                _ = Directory.CreateDirectory(path);
            }

            RestrictDirectory(path);
        }

        /// <summary>
        /// 收紧目录访问
        /// </summary>
        /// <param name="path">目录路径</param>
        /// <exception cref="InvalidOperationException">Windows 身份无安全标识符时抛出</exception>
        private static void RestrictDirectory(string path)
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
                return;
            }

            RestrictWindowsDirectoryAccess(path);
        }

        /// <summary>
        /// 收紧 Windows 目录 ACL，并让新建子项继承
        /// </summary>
        /// <param name="path">目录路径</param>
        /// <exception cref="InvalidOperationException">Windows 身份无安全标识符时抛出</exception>
        [SupportedOSPlatform("windows")]
        private static void RestrictWindowsDirectoryAccess(string path)
        {
            var currentUser = WindowsIdentity.GetCurrent().User
                ?? throw new InvalidOperationException("The current Windows identity has no security identifier, so the sensitive directory cannot be restricted.");
            var security = new DirectorySecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            var inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            security.AddAccessRule(new FileSystemAccessRule(currentUser, FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, inheritance, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(path).SetAccessControl(security);
        }

        /// <summary>
        /// 收紧 Windows ACL
        /// </summary>
        /// <param name="path">文件路径</param>
        /// <exception cref="InvalidOperationException">Windows 身份无安全标识符时抛出</exception>
        [SupportedOSPlatform("windows")]
        private static void RestrictWindowsAccess(string path)
        {
            var currentUser = WindowsIdentity.GetCurrent().User
                ?? throw new InvalidOperationException("The current Windows identity has no security identifier, so the sensitive file cannot be restricted.");
            var security = new FileSecurity();
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            security.AddAccessRule(new FileSystemAccessRule(currentUser, FileSystemRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
            new FileInfo(path).SetAccessControl(security);
        }
    }
}
