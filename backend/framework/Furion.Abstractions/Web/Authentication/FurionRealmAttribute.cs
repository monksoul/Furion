// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 声明端点接受的令牌所属域
/// </summary>
/// <remarks>
/// 用在控制器、动作、hub 类型或 hub 方法上。
/// 不写时只接受宿主域令牌。
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class FurionRealmAttribute : Attribute
{
    /// <summary>
    /// 宿主域
    /// </summary>
    /// <remarks>
    /// 解析为配置的宿主域权威插件标识。
    /// </remarks>
    public const string Host = "host";

    /// <summary>
    /// 端点所属插件的域
    /// </summary>
    /// <remarks>
    /// 解析为声明端点的插件标识。
    /// </remarks>
    public const string Self = "self";

    /// <summary>
    /// 任意已注册域
    /// </summary>
    public const string Any = "*";

    /// <summary>
    /// 创建域声明
    /// </summary>
    /// <param name="realms">接受的域标识，可为 <see cref="Host" />、<see cref="Self" />、<see cref="Any" /> 或插件标识</param>
    /// <exception cref="ArgumentNullException">域清单为 null 时抛出</exception>
    /// <exception cref="ArgumentException">域清单为空或只含空白项时抛出</exception>
    public FurionRealmAttribute(params string[] realms)
    {
        ArgumentNullException.ThrowIfNull(realms);
        Realms = [.. realms.Where(static realm => !string.IsNullOrWhiteSpace(realm)).Select(static realm => realm.Trim())];
        if (Realms.Count == 0)
        {
            throw new ArgumentException("At least one realm identifier is required.", nameof(realms));
        }
    }

    /// <summary>
    /// 接受的域标识清单
    /// </summary>
    public IReadOnlyList<string> Realms { get; }
}
