// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Security;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Furion.Identity.Tests;

/// <summary>
/// 令牌签名密钥持久化的测试
/// </summary>
/// <remarks>
/// 零配置也要能启动，没有显式配置时首次生成并落盘，之后重启复用同一把密钥。
/// 文件损坏时抛错并给出路径，绝不静默重建。
/// </remarks>
public sealed class FurionIdentitySigningSecretStoreTests
{
    /// <summary>
    /// 未配置时生成并落盘，重复解析复用同一把密钥
    /// </summary>
    [Test]
    public async Task Resolve_NoConfiguration_GeneratesAndReusesSecret()
    {
        var directory = CreateTempDirectory();
        try
        {
            var first = FurionIdentitySigningSecretStore.Resolve("furion-identity", directory, configured: null, logger: null);
            await Assert.That(File.Exists(Path.Combine(directory, FurionIdentitySigningSecretStore.FileName))).IsTrue();

            var second = FurionIdentitySigningSecretStore.Resolve("furion-identity", directory, configured: null, logger: null);

            await Assert.That(second).IsEqualTo(first);
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 显式配置优先于持久化文件
    /// </summary>
    [Test]
    public async Task Resolve_ConfiguredSecret_Wins()
    {
        var directory = CreateTempDirectory();
        try
        {
            const string configured = "configured-secret-value";

            var resolved = FurionIdentitySigningSecretStore.Resolve("furion-identity", directory, configured, logger: null);

            await Assert.That(resolved).IsEqualTo(configured);
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 持久化文件损坏时抛错并给出路径
    /// </summary>
    [Test]
    public async Task Resolve_CorruptFile_Throws()
    {
        var directory = CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, FurionIdentitySigningSecretStore.FileName);
            File.WriteAllText(path, "not-a-valid-secret");

            var exception = (await Assert.That(() => FurionIdentitySigningSecretStore.Resolve("furion-identity", directory, configured: null, logger: null)).ThrowsExactly<InvalidOperationException>())!;

            await Assert.That(exception.Message).Contains(path);
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 生成的签名密钥文件只对当前账号开放
    /// </summary>
    /// <remarks>
    /// Windows 断言 ACL 已断开继承且只含当前账号、SYSTEM 与管理员组，Unix 只允许属主读写。
    /// </remarks>
    [Test]
    public async Task Resolve_GeneratedSecretFile_IsOwnerOnlyOnWindowsAndUnix()
    {
        var directory = CreateTempDirectory();
        try
        {
            _ = FurionIdentitySigningSecretStore.Resolve("furion-identity", directory, configured: null, logger: null);

            var path = Path.Combine(directory, FurionIdentitySigningSecretStore.FileName);
            await Assert.That(File.Exists(path)).IsTrue();
            await Assert.That(File.Exists(path + ".tmp")).IsFalse();
            if (OperatingSystem.IsWindows())
            {
                await AssertWindowsOwnerOnlyDaclAsync(path);
            }
            else
            {
                await Assert.That(File.GetUnixFileMode(path)).IsEqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 并发首次启动时所有调用拿到同一把密钥
    /// </summary>
    /// <remarks>
    /// 只有一份密钥成为正式文件，其余调用读取同一份，签发的令牌不会因并发首启而分裂。
    /// </remarks>
    [Test]
    public async Task Resolve_ConcurrentFirstStart_AllCallersUseSameSecret()
    {
        var directory = CreateTempDirectory();
        try
        {
            const int callers = 8;
            var secrets = new string[callers];
            var exceptions = new List<Exception>();
            using (var barrier = new Barrier(callers))
            {
                Parallel.For(0, callers, index =>
                {
                    try
                    {
                        _ = barrier.SignalAndWait(TimeSpan.FromSeconds(30));
                        secrets[index] = FurionIdentitySigningSecretStore.Resolve("furion-identity", directory, configured: null, logger: null);
                    }
                    catch (Exception exception)
                    {
                        lock (exceptions)
                        {
                            exceptions.Add(exception);
                        }
                    }
                });
            }

            await Assert.That(exceptions).IsEmpty().Because("concurrent first start must converge without exceptions");
            await Assert.That(secrets.Distinct(StringComparer.Ordinal).Count()).IsEqualTo(1).Because("every caller must use the single persisted signing secret");
            var stored = File.ReadAllText(Path.Combine(directory, FurionIdentitySigningSecretStore.FileName)).Trim();
            await Assert.That(secrets[0]).IsEqualTo(stored);
        }
        finally
        {
            DeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 断言 Windows 签名密钥文件访问规则只含当前账号、SYSTEM 与管理员组
    /// </summary>
    /// <param name="path">签名密钥文件路径</param>
    [SupportedOSPlatform("windows")]
    private static async Task AssertWindowsOwnerOnlyDaclAsync(string path)
    {
        var security = new FileInfo(path).GetAccessControl();
        var rules = security
            .GetAccessRules(includeExplicit: true, includeInherited: false, targetType: typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .ToArray();
        var currentUser = WindowsIdentity.GetCurrent().User;
        SecurityIdentifier[] permitted =
        [
            currentUser!,
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null)
        ];

        await Assert.That(security.AreAccessRulesProtected).IsTrue().Because("inherited access rules must be removed from the signing secret file.");
        await Assert.That(rules).IsNotEmpty();
        await Assert.That(rules.All(rule => rule.AccessControlType == AccessControlType.Allow)).IsTrue();

        var identities = rules.Select(rule => (SecurityIdentifier)rule.IdentityReference).ToArray();
        await Assert.That(identities).Contains(currentUser!);
        await Assert.That(identities).DoesNotContain(new SecurityIdentifier(WellKnownSidType.WorldSid, null));
        await Assert.That(identities).DoesNotContain(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null));
        await Assert.That(identities).DoesNotContain(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null));
        await Assert.That(identities.Where(identity => !permitted.Contains(identity)).ToArray()).IsEmpty();
    }

    /// <summary>
    /// 创建临时目录
    /// </summary>
    /// <returns>目录路径</returns>
    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-identity-secret-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>
    /// 删除临时目录
    /// </summary>
    /// <param name="directory">目录路径</param>
    private static void DeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _ = exception;
        }
    }
}
