// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件包作者信任管理面
/// </summary>
/// <remarks>
/// 仅宿主与管理控制台槽位插件可用。
/// 运行时批准与撤销受信作者公钥指纹，配合包的作者签名使用。
/// 配置里静态声明的受信指纹只读不可撤销。
/// </remarks>
public interface IFurionPluginTrustAdministration
{
    /// <summary>
    /// 全部受信作者公钥指纹
    /// </summary>
    /// <remarks>
    /// 指纹是作者公钥的 SHA-256 摘要，用来判断包由谁签名。
    /// 含运行时批准与配置里静态声明的受信指纹。
    /// </remarks>
    IReadOnlyList<FurionAuthorTrustEntry> TrustedAuthors { get; }

    /// <summary>
    /// 批准作者公钥指纹并加入受信库
    /// </summary>
    /// <remarks>
    /// 重复批准不改变受信结果。
    /// 批准后这位作者签名的包在严格策略下也能安装。
    /// </remarks>
    /// <param name="fingerprint">作者公钥指纹，SHA-256 SPKI DER 大写十六进制</param>
    /// <param name="label">管理员可读标签，默认空</param>
    /// <param name="approvedBy">批准人标识，默认空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">指纹为 null 时抛出</exception>
    /// <exception cref="ArgumentException">指纹为空或不是 64 个十六进制字符时抛出</exception>
    Task ApproveAuthorAsync(string fingerprint, string? label = null, string? approvedBy = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 撤销作者公钥指纹
    /// </summary>
    /// <remarks>
    /// 只撤销运行时批准的指纹，配置里静态声明的受信指纹撤销不了。
    /// 撤销不存在的指纹不会有动作。
    /// </remarks>
    /// <param name="fingerprint">作者公钥指纹</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">指纹为 null 时抛出</exception>
    /// <exception cref="ArgumentException">指纹为空或不是 64 个十六进制字符时抛出</exception>
    Task RevokeAuthorAsync(string fingerprint, CancellationToken cancellationToken = default);
}
