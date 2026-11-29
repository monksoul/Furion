// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime;

/// <summary>
/// 启动通知收集器
/// </summary>
/// <remarks>
/// 每次收集每个插件最多 4 条，总计最多 16 条，超出部分丢弃。
/// </remarks>
internal sealed class FurionStartupNoticeCollector
{
    /// <summary>
    /// 每个插件单次最多接收的通知行数
    /// </summary>
    private const int MaxPerPlugin = 4;

    /// <summary>
    /// 全局最多保留的通知行数
    /// </summary>
    private const int MaxTotal = 16;

    /// <summary>
    /// 已收集的通知行
    /// </summary>
    private readonly List<(string PluginId, string Text)> _notices = [];

    /// <summary>
    /// 收集锁
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// 收集一个插件的通知行
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="notices">通知行，空时忽略</param>
    public void Collect(string pluginId, IEnumerable<string>? notices)
    {
        if (string.IsNullOrWhiteSpace(pluginId) || notices is null)
        {
            return;
        }

        lock (_gate)
        {
            var accepted = 0;
            foreach (var notice in notices)
            {
                if (accepted >= MaxPerPlugin || _notices.Count >= MaxTotal)
                {
                    break;
                }

                if (string.IsNullOrWhiteSpace(notice))
                {
                    continue;
                }

                var sanitized = FurionSecurityAudit.Sanitize(notice).Trim();
                if (sanitized.Length == 0)
                {
                    continue;
                }

                _notices.Add((pluginId, sanitized));
                accepted++;
            }
        }
    }

    /// <summary>
    /// 取通知行快照
    /// </summary>
    /// <returns>按收集顺序排列的通知行</returns>
    public (string PluginId, string Text)[] Snapshot()
    {
        lock (_gate)
        {
            return [.. _notices];
        }
    }
}
