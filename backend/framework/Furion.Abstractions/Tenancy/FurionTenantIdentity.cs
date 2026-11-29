// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;

namespace Furion.Tenancy;

/// <summary>
/// 租户标识
/// </summary>
/// <remarks>
/// 标识不合法时构造即失败，大写字母与 Windows 保留设备名一律拒绝。
/// 只允许小写 ASCII 字母、数字、点、下划线、连字符，长度 1 至 128。
/// 不得以点开头或结尾，不得含连续两点。
/// </remarks>
public sealed record FurionTenantIdentity
{
    /// <summary>
    /// 租户标识最大长度
    /// </summary>
    private const int MaxTenantIdLength = 128;

    /// <summary>
    /// 初始化租户标识
    /// </summary>
    /// <param name="tenantId">租户标识</param>
    /// <param name="name">租户名称，默认空</param>
    /// <exception cref="ArgumentNullException">租户标识为 null 时抛出</exception>
    /// <exception cref="ArgumentException">租户标识为空或只含空白时抛出</exception>
    /// <exception cref="FurionTenantException">租户标识语法非法时抛出</exception>
    public FurionTenantIdentity(string tenantId, string? name = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        if (!IsValid(tenantId))
        {
            throw FurionTenantException.InvalidTenantId(tenantId);
        }

        TenantId = tenantId;
        Name = name;
    }

    /// <summary>
    /// 租户标识
    /// </summary>
    public string TenantId { get; }

    /// <summary>
    /// 租户名称，可为空
    /// </summary>
    public string? Name { get; }

    /// <summary>
    /// 判断两个租户标识是否表示同一租户
    /// </summary>
    /// <remarks>
    /// 只比较租户标识，名称是展示信息，不参与相等性。
    /// </remarks>
    /// <param name="other">另一个租户标识</param>
    /// <returns>租户标识相同返回真</returns>
    public bool Equals(FurionTenantIdentity? other) =>
        other is not null && string.Equals(TenantId, other.TenantId, StringComparison.Ordinal);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(TenantId);

    /// <summary>
    /// 判断租户标识语法是否合法
    /// </summary>
    /// <remarks>
    /// 只校验格式，不检查租户是否存在。
    /// </remarks>
    /// <param name="tenantId">待校验的租户标识</param>
    /// <returns>语法合法返回真</returns>
    private static bool IsValid(string tenantId)
    {
        if (tenantId.Length > MaxTenantIdLength || tenantId[0] == '.' || tenantId[^1] == '.' || tenantId.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var character in tenantId)
        {
            if (!char.IsAsciiLetterLower(character) && !char.IsAsciiDigit(character) && character is not ('.' or '-' or '_'))
            {
                return false;
            }
        }

        foreach (var segment in tenantId.Split('.'))
        {
            if (FurionReservedDeviceNames.IsReservedPortName(segment))
            {
                return false;
            }
        }

        return true;
    }
}
