// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Furion.Sandbox.Security;

/// <summary>
/// 上传暂存文件的仅当前账号访问规则
/// </summary>
/// <remarks>
/// 其他账号无法读取写入中的插件包。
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
            ?? throw new InvalidOperationException("The current Windows identity has no security identifier, so the upload spool file cannot be restricted.");
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(currentUser, FileSystemRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
        return security;
    }
}
