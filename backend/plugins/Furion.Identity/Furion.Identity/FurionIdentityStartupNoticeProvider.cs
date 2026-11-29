// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;

namespace Furion.Identity;

/// <summary>
/// 向启动横幅提供初始管理员凭据
/// </summary>
/// <remarks>
/// 本次启动生成初始管理员时返回用户名与凭据文件路径两行。
/// 没有生成时返回空集合。
/// </remarks>
/// <param name="notice">初始管理员凭据记录器</param>
internal sealed class FurionIdentityStartupNoticeProvider(FurionIdentityInitialAdminNotice notice) : IFurionStartupNoticeProvider
{
    /// <inheritdoc />
    public IEnumerable<string> GetStartupNotices()
    {
        var credentials = notice.Snapshot();
        return credentials is null
            ? []
            : [$"initial administrator: {credentials.Value.UserName}", $"credentials file: {credentials.Value.Path}"];
    }
}
