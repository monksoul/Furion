// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Furion.Sandbox.Security;

/// <summary>
/// 插件包与审计文件的仅当前账号访问规则
/// </summary>
/// <remarks>
/// 其他账号无法读取上传暂存包与审计文件。
/// 只保留当前账号、SYSTEM 与管理员组的完全控制。
/// </remarks>
internal static class FurionSandboxOwnerOnlyAcl
{
    /// <summary>
    /// 创建仅当前账号、SYSTEM 与管理员组可访问的文件安全描述
    /// </summary>
    /// <returns>文件安全描述</returns>
    /// <exception cref="InvalidOperationException">当前身份没有安全标识符时抛出</exception>
    [SupportedOSPlatform("windows")]
    internal static FileSecurity Create()
    {
        var currentUser = WindowsIdentity.GetCurrent().User
            ?? throw new InvalidOperationException("The current Windows identity has no security identifier, so the file cannot be restricted.");
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(currentUser, FileSystemRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        return security;
    }

    /// <summary>
    /// 把文件权限收紧为仅当前账号访问
    /// </summary>
    /// <param name="path">文件完整路径</param>
    /// <exception cref="ArgumentException">路径含非法字符或为空时抛出</exception>
    /// <exception cref="InvalidOperationException">Windows 下取不到当前身份的安全标识符时抛出</exception>
    /// <exception cref="IOException">权限设置失败时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">无权修改权限时抛出</exception>
    internal static void Apply(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            new FileInfo(path).SetAccessControl(Create());
            return;
        }

        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }
}
