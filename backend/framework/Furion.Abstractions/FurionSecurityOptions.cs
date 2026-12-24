// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;

namespace Furion;

/// <summary>
/// 安全分组选项
/// </summary>
/// <remarks>
/// 控制插件端点与 hub 是否默认要求登录，以及宿主域权威插件标识。
/// 配置节 <c>Furion:Security</c>。
/// </remarks>
public sealed class FurionSecurityOptions
{
    /// <summary>
    /// 插件端点与 hub 是否默认要求登录
    /// </summary>
    /// <remarks>
    /// 默认关。
    /// 开启后，没有 <c>[Authorize]</c> 也没有 <c>[AllowAnonymous]</c> 的插件端点与 hub 要求登录。
    /// 无论开关如何，宿主启动时都会记录一份未标注授权的插件端点与 hub 清单。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public bool RequirePluginAuthorization
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    }

    /// <summary>
    /// 宿主域权威插件标识
    /// </summary>
    /// <remarks>
    /// 默认 <see cref="FurionDefaults.DefaultHostRealmPluginId" />。
    /// 未声明接受域的端点只接受本域令牌，没有签发方的令牌也按本域解析守门。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public string HostRealmPluginId
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = FurionDefaults.DefaultHostRealmPluginId;

    /// <summary>
    /// 冻结标记
    /// </summary>
    private bool _frozen;

    /// <summary>
    /// 校验配置是否合法
    /// </summary>
    /// <exception cref="ArgumentException">宿主域权威插件标识不是合法插件标识时抛出</exception>
    internal void Validate()
    {
        if (!FurionPluginIds.IsValid(HostRealmPluginId))
        {
            throw new ArgumentException("HostRealmPluginId must be a valid plugin identifier.", nameof(HostRealmPluginId));
        }

        _frozen = true;
    }

    /// <summary>
    /// 创建独立快照
    /// </summary>
    /// <returns>分组配置的副本</returns>
    internal FurionSecurityOptions Snapshot() => (FurionSecurityOptions)MemberwiseClone();

    /// <summary>
    /// 选项冻结后拒绝修改
    /// </summary>
    /// <exception cref="NotSupportedException">选项已冻结时抛出</exception>
    private void ThrowIfFrozen()
    {
        if (_frozen)
        {
            throw new NotSupportedException("Furion security options cannot be modified after the host has started.");
        }
    }
}
