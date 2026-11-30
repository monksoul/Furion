// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Plugins.Packaging;

/// <summary>
/// 受信作者公钥指纹库的读写面
/// </summary>
/// <remarks>
/// 大脑内部实现，不是公开契约。
/// 公开面只有管理契约 <see cref="IFurionPluginTrustAdministration" />。
/// 配置里的受信指纹不能被管理面删除，卸载插件也不会删除受信作者。
/// </remarks>
internal interface IFurionPackageTrustStore
{
    /// <summary>
    /// 全部受信作者条目快照
    /// </summary>
    /// <remarks>
    /// 合并配置静态受信与运行时批准，按指纹排序。
    /// </remarks>
    IReadOnlyList<FurionAuthorTrustEntry> Entries { get; }

    /// <summary>
    /// 判断公钥指纹是否受信
    /// </summary>
    /// <param name="fingerprint">作者公钥指纹，大小写不敏感</param>
    /// <returns>受信返回真</returns>
    /// <exception cref="ArgumentNullException">指纹为空时抛出</exception>
    /// <exception cref="ArgumentException">指纹为空或不是 64 个十六进制字符时抛出</exception>
    bool Contains(string fingerprint);

    /// <summary>
    /// 批准并持久化作者公钥指纹
    /// </summary>
    /// <remarks>
    /// 重复批准同一指纹不会报错。
    /// 已是配置来源的条目保留来源不变。
    /// </remarks>
    /// <param name="fingerprint">作者公钥指纹</param>
    /// <param name="label">管理员可读标签，可为空，默认空</param>
    /// <param name="approvedBy">批准人标识，可为空，默认空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">指纹为空时抛出</exception>
    /// <exception cref="ArgumentException">指纹为空或不是 64 个十六进制字符时抛出</exception>
    Task AddAsync(string fingerprint, string? label = null, string? approvedBy = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 撤销作者公钥指纹
    /// </summary>
    /// <remarks>
    /// 只能撤销运行时批准的指纹。
    /// 配置静态受信指纹删不掉。
    /// 撤销不存在的指纹不会报错。
    /// </remarks>
    /// <param name="fingerprint">作者公钥指纹</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">指纹为空时抛出</exception>
    /// <exception cref="ArgumentException">指纹为空或不是 64 个十六进制字符时抛出</exception>
    Task RemoveAsync(string fingerprint, CancellationToken cancellationToken = default);
}
