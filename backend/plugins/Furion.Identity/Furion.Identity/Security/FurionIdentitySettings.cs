// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity.Security;

/// <summary>
/// 身份插件内部选项持有者
/// </summary>
/// <param name="value">已绑定的身份选项</param>
internal sealed class FurionIdentitySettings(FurionIdentityOptions value)
{
    /// <summary>
    /// 已绑定的身份选项
    /// </summary>
    public FurionIdentityOptions Value { get; } = value;
}
