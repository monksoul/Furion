// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Configuration;

namespace Furion.Web.Frontend;

/// <summary>
/// 前端脚本注入管理面
/// </summary>
/// <remarks>
/// 读写运行时配置节 <c>Furion:Frontend:Scripts</c>。
/// 仅宿主与管理控制台槽位插件可用。
/// 写入后下一次前端页面响应按新脚本注入，不重启。
/// </remarks>
public interface IFurionFrontendScriptAdministration
{
    /// <summary>
    /// 运行时配置写入是否可用
    /// </summary>
    /// <remarks>
    /// 宿主没有挂载运行时配置源时为假。
    /// </remarks>
    bool IsAvailable { get; }

    /// <summary>
    /// 读取运行时配置节里的脚本清单
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按配置下标顺序排列的脚本清单</returns>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    Task<IReadOnlyList<FurionFrontendScript>> ReadAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 用一份脚本清单整体替换运行时配置里的脚本节
    /// </summary>
    /// <param name="scripts">待写入的脚本清单</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>实际改动的配置键数量</returns>
    /// <exception cref="ArgumentNullException">脚本清单为空时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    /// <exception cref="FurionConfigurationException">脚本清单非法或运行时配置源未挂载时抛出</exception>
    Task<int> ReplaceAsync(IReadOnlyList<FurionFrontendScript> scripts, CancellationToken cancellationToken = default);
}
