// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;

namespace Furion.Web.Frontend;

/// <summary>
/// 前端脚本注入项校验规则
/// </summary>
/// <remarks>
/// 限制条数、单条标题与内容长度，并规范化目标插件标识。
/// </remarks>
internal static class FurionFrontendScriptRules
{
    /// <summary>
    /// 校验并规范化脚本清单
    /// </summary>
    /// <param name="scripts">待写入的脚本清单</param>
    /// <returns>规范化后的脚本清单</returns>
    /// <exception cref="FurionConfigurationException">清单为空、条数或长度超限、内容为空、标题超长、位置非法或目标插件标识非法时抛出</exception>
    internal static IReadOnlyList<FurionFrontendScript> Validate(IReadOnlyList<FurionFrontendScript>? scripts)
    {
        if (scripts is null)
        {
            throw FurionConfigurationException.InvalidRequest("A frontend script list is required.");
        }

        if (scripts.Count > FurionDefaults.MaxFrontendScripts)
        {
            throw FurionConfigurationException.InvalidRequest(
                $"At most {FurionDefaults.MaxFrontendScripts} frontend scripts are allowed.");
        }

        var normalized = new List<FurionFrontendScript>(scripts.Count);
        var total = 0;
        foreach (var script in scripts)
        {
            if (!TryNormalize(script, out var item))
            {
                throw FurionConfigurationException.InvalidRequest(
                    $"Frontend script at index {normalized.Count} has an invalid placement, empty content, oversized title or content or invalid target plugin id.");
            }

            total += item.Content.Length;
            if (total > FurionDefaults.MaxFrontendScriptsTotalLength)
            {
                throw FurionConfigurationException.InvalidRequest(
                    $"The frontend scripts exceed the total content limit of {FurionDefaults.MaxFrontendScriptsTotalLength} characters.");
            }

            normalized.Add(item);
        }

        return normalized;
    }

    /// <summary>
    /// 校验并规范化单条脚本注入项
    /// </summary>
    /// <param name="script">原始脚本注入项</param>
    /// <param name="normalized">规范化后的脚本注入项，失败时为空</param>
    /// <returns>合法时返回真</returns>
    internal static bool TryNormalize(FurionFrontendScript? script, out FurionFrontendScript normalized)
    {
        normalized = null!;
        if (script is null
            || script.Placement is not (FurionFrontendScriptPlacement.Head or FurionFrontendScriptPlacement.Body)
            || string.IsNullOrWhiteSpace(script.Content)
            || script.Content.Length > FurionDefaults.MaxFrontendScriptContentLength)
        {
            return false;
        }

        var target = string.IsNullOrWhiteSpace(script.TargetPluginId) ? null : script.TargetPluginId.Trim();
        if (target is not null && !FurionPluginIds.IsValid(target))
        {
            return false;
        }

        var title = string.IsNullOrWhiteSpace(script.Title) ? null : script.Title.Trim();
        if (title is not null && title.Length > FurionDefaults.MaxFrontendScriptTitleLength)
        {
            return false;
        }

        normalized = new FurionFrontendScript(script.Content, script.Placement, target, title);
        return true;
    }
}
