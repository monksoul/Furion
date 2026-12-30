// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Globalization;

namespace Furion.Web.Frontend;

/// <summary>
/// 前端脚本注入管理面的实现
/// </summary>
/// <param name="configuration">宿主配置，可为空</param>
/// <param name="logger">日志记录器，默认空时不记非法配置项</param>
internal sealed class FurionFrontendScriptAdministration(IConfiguration? configuration, ILogger? logger = null)
    : IFurionFrontendScriptAdministration
{
    /// <inheritdoc />
    public bool IsAvailable => Provider is not null;

    /// <inheritdoc />
    /// <remarks>
    /// 只读取运行时配置节里的条目，不含宿主与插件提供者的贡献。
    /// </remarks>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public Task<IReadOnlyList<FurionFrontendScript>> ReadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(FurionFrontendScriptCatalog.ReadConfiguredScripts(configuration, logger));
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">脚本清单为空时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    /// <exception cref="FurionConfigurationException">脚本清单非法或运行时配置源未挂载时抛出</exception>
    public Task<int> ReplaceAsync(IReadOnlyList<FurionFrontendScript> scripts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scripts);
        cancellationToken.ThrowIfCancellationRequested();
        var provider = Provider ?? throw FurionConfigurationException.Unavailable(
            "The Furion runtime configuration source is not mounted. Call IConfigurationBuilder.AddFurionConfiguration() first.");
        var validated = FurionFrontendScriptRules.Validate(scripts);
        var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < validated.Count; index++)
        {
            var script = validated[index];
            var prefix = index.ToString(CultureInfo.InvariantCulture);
            values[prefix + ":content"] = script.Content;
            values[prefix + ":placement"] = script.Placement is FurionFrontendScriptPlacement.Body ? "body" : "head";
            if (script.TargetPluginId is not null)
            {
                values[prefix + ":target"] = script.TargetPluginId;
            }

            if (script.Title is not null)
            {
                values[prefix + ":title"] = script.Title;
            }
        }

        return Task.FromResult(provider.ReplaceSection(FurionDefaults.FrontendScriptsConfigurationSection, values, FurionDefaults.BrainId));
    }

    /// <summary>
    /// 运行时配置提供程序
    /// </summary>
    /// <returns>运行时配置提供程序，未挂载时为空</returns>
    private FurionConfigurationProvider? Provider => configuration?.GetFurionConfiguration();
}
