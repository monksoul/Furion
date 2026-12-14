// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Diagnostics.Runtime;
using System.Net;
using System.Text.Json;

namespace Furion.Diagnose;

/// <summary>
/// 插件卸载残留的转储采集与 GC 根分析器
/// </summary>
/// <remarks>
/// 分析任意 Furion 宿主的内存转储，不加载不执行插件代码。
/// </remarks>
internal static partial class FurionResidueDumper
{
    /// <summary>
    /// 从宿主管理面聚合结构化诊断发现
    /// </summary>
    /// <remarks>
    /// 端点读不到时登记一条证据缺口，已读到的发现照常返回。
    /// </remarks>
    /// <param name="httpBase">管理面基地址，含管理台挂载前缀，为空时返回空列表</param>
    /// <param name="bearerToken">读取端点所需访问令牌，不需要权限时传空</param>
    /// <param name="pluginId">目标插件标识，空时聚合全部插件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>诊断发现列表</returns>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public static async Task<IReadOnlyList<FurionDiagnosticFinding>> TryFetchManagementFindingsAsync(
        string? httpBase,
        string? bearerToken,
        string? pluginId,
        CancellationToken cancellationToken = default) =>
        (await TryFetchManagementAsync(httpBase, bearerToken, pluginId, cancellationToken).ConfigureAwait(false)).Findings;

    /// <summary>
    /// 用同一份管理面响应聚合结构化发现与残留报告原文
    /// </summary>
    /// <param name="httpBase">管理面基地址，含管理台挂载前缀，为空时返回空结果</param>
    /// <param name="bearerToken">读取端点所需访问令牌，不需要权限时传空</param>
    /// <param name="pluginId">目标插件标识，空时聚合全部插件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>管理面发现与对应的残留报告原文</returns>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public static async Task<(IReadOnlyList<FurionDiagnosticFinding> Findings, string? ManagementReport)> TryFetchManagementAsync(
        string? httpBase,
        string? bearerToken,
        string? pluginId,
        CancellationToken cancellationToken = default)
    {
        var findings = new List<FurionDiagnosticFinding>();
        if (string.IsNullOrWhiteSpace(httpBase))
        {
            return (findings, null);
        }

        using var client = new ToolManagementClient(httpBase, bearerToken, TimeSpan.FromSeconds(5));
        string? residueReport = null;

        var residueRead = await client.TryReadJsonAsync(ResidueEndpoint, cancellationToken: cancellationToken, handle: document =>
        {
            var root = document.RootElement;
            residueReport = root.GetRawText();
            if (root.ValueKind == JsonValueKind.Object)
            {
                AddResidueCategory(findings, root, "leaks", FurionDiagnoseCodes.ResidueLeakSuspected, FurionDiagnosticSeverity.Error,
                    "still has a live load context", "Restart the host to release its load contexts, then rerun diagnosis; keep the dump to inspect the GC root chains.");
                AddResidueCategory(findings, root, "unknown", FurionDiagnoseCodes.Inconclusive, FurionDiagnosticSeverity.Info,
                    "has a load context with an unknown owner", "Rerun with --plugin-id <id> when the owning plugin is known; inspect the dump if the residue persists.");
                AddResidueCategory(findings, root, "staleBackup", FurionDiagnoseCodes.PendingRestart, FurionDiagnosticSeverity.Warning,
                    "left a stale backup after upgrade", "Restart the host to flush the backup, then rerun diagnosis.");
                return;
            }

            if (root.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            foreach (var row in root.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                var target = ReadResidueString(row, "pluginId") ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(pluginId) && !string.Equals(target, pluginId, StringComparison.Ordinal))
                {
                    continue;
                }

                var status = ReadResidueString(row, "status");
                var leaks = ReadResidueLeaks(row);
                switch (status)
                {
                    case "leak-suspected":
                        findings.Add(new FurionDiagnosticFinding(
                            FurionDiagnoseCodes.ResidueLeakSuspected,
                            FurionDiagnosticSeverity.Error,
                            target,
                            WithLeakDetails($"The host marked plugin '{target}' as leak-suspected after unload.", leaks),
                            WithLeakFixes("Restart the host to release its load contexts, then rerun diagnosis; keep the dump to inspect the GC root chains.", leaks)));
                        break;
                    case "restart-pending":
                        findings.Add(new FurionDiagnosticFinding(
                            FurionDiagnoseCodes.ResidueRestartPending,
                            FurionDiagnosticSeverity.Warning,
                            target,
                            WithLeakDetails($"Plugin '{target}' was unloaded but its load context releases only on host restart.", leaks),
                            WithLeakFixes("Run 'furion restart --http <base-url>' or restart the host; unloading again without a restart will not release it.", leaks)));
                        break;
                    default:
                        if (leaks.Count > 0)
                        {
                            findings.Add(new FurionDiagnosticFinding(
                                FurionDiagnoseCodes.ResidueLeakSuspected,
                                FurionDiagnosticSeverity.Error,
                                target,
                                WithLeakDetails($"The host reported retained holders for plugin '{target}'.", leaks),
                                WithLeakFixes("Release the reported holders, then rerun diagnosis.", leaks)));
                        }
                        else if (!string.Equals(status, "clean", StringComparison.OrdinalIgnoreCase))
                        {
                            findings.Add(new FurionDiagnosticFinding(
                                FurionDiagnoseCodes.Inconclusive,
                                FurionDiagnosticSeverity.Warning,
                                target,
                                $"The host reported plugin '{target}' with residue status '{status ?? "missing"}', which is not confirmed clean.",
                                "Inspect the host logs and management residue report, wait for pending work to settle, then rerun diagnosis."));
                        }

                        break;
                }

                if (row.TryGetProperty("staleBackup", out var staleBackup) && staleBackup.ValueKind == JsonValueKind.True)
                {
                    findings.Add(new FurionDiagnosticFinding(
                        FurionDiagnoseCodes.PendingRestart,
                        FurionDiagnosticSeverity.Warning,
                        target,
                        $"Plugin '{target}' left a stale upgrade backup; the startup or periodic residue sweep retries its deletion.",
                        "Restart the host to finish deleting the stale backup, then rerun diagnosis; the backup no longer holds a rollback copy and does not by itself keep a load context alive."));
                }

                var incompleteProbes = ReadIncompleteProbeSources(row);
                if (incompleteProbes.Count > 0)
                {
                    findings.Add(new FurionDiagnosticFinding(
                        FurionDiagnoseCodes.Inconclusive,
                        FurionDiagnosticSeverity.Warning,
                        target,
                        $"Residue probe(s) for plugin '{target}' did not complete: {string.Join(", ", incompleteProbes)}; whether they still hold references is unknown, not clean.",
                        "Restart the host or rerun diagnosis after the host settles; a failed or unknown probe result is not a clean result."));
                }
            }
        }).ConfigureAwait(false);
        AddManagementEvidenceGap(findings, residueRead, ResidueEndpoint);

        var pendingRead = await client.TryReadJsonAsync(PendingRestartsEndpoint, cancellationToken: cancellationToken, handle: document =>
        {
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                AddResidueCategory(findings, root, "leaks", FurionDiagnoseCodes.ResidueLeakSuspected, FurionDiagnosticSeverity.Error,
                    "still has a live load context", "Restart the host to release its load contexts, then rerun diagnosis; keep the dump to inspect the GC root chains.");
                AddResidueCategory(findings, root, "unknown", FurionDiagnoseCodes.Inconclusive, FurionDiagnosticSeverity.Info,
                    "has a load context with an unknown owner", "Rerun with --plugin-id <id> when the owning plugin is known; inspect the dump if the residue persists.");
                AddResidueCategory(findings, root, "staleBackup", FurionDiagnoseCodes.PendingRestart, FurionDiagnosticSeverity.Warning,
                    "left a stale backup after upgrade", "Restart the host to flush the backup, then rerun diagnosis.");
                return;
            }

            if (root.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            foreach (var row in root.EnumerateArray())
            {
                var target = row.TryGetProperty("pluginId", out var pluginIdNode) ? pluginIdNode.GetString() ?? string.Empty : string.Empty;
                if (!string.IsNullOrWhiteSpace(pluginId) && !string.Equals(target, pluginId, StringComparison.Ordinal))
                {
                    continue;
                }

                var reason = row.TryGetProperty("reason", out var reasonNode) ? reasonNode.GetString() : null;
                findings.Add(new FurionDiagnosticFinding(
                    FurionDiagnoseCodes.PendingRestart,
                    FurionDiagnosticSeverity.Warning,
                    target,
                    $"Plugin '{target}' waits for a host restart to take effect{(string.IsNullOrEmpty(reason) ? string.Empty : ": " + reason)}.",
                    "Restart the host or run 'furion restart --http <base-url>' to flush pending uninstall/disable work."));
            }
        }).ConfigureAwait(false);
        AddManagementEvidenceGap(findings, pendingRead, PendingRestartsEndpoint);

        var pluginsEndpointUsable = false;
        var listedPluginFound = false;
        var pluginsRead = await client.TryReadJsonAsync(PluginsEndpoint, cancellationToken: cancellationToken, handle: document =>
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("items", out var items)
                || items.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            pluginsEndpointUsable = true;
            foreach (var row in items.EnumerateArray())
            {
                var target = row.TryGetProperty("pluginId", out var pluginIdNode) ? pluginIdNode.GetString() ?? string.Empty : string.Empty;
                if (!string.IsNullOrWhiteSpace(pluginId) && !string.Equals(target, pluginId, StringComparison.Ordinal))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(pluginId))
                {
                    listedPluginFound = true;
                }

                var state = row.TryGetProperty("state", out var stateNode) ? stateNode.GetString() ?? string.Empty : string.Empty;
                if (string.Equals(state, "failed", StringComparison.OrdinalIgnoreCase))
                {
                    findings.Add(new FurionDiagnosticFinding(
                        FurionDiagnoseCodes.PluginFailed,
                        FurionDiagnosticSeverity.Error,
                        target,
                        $"Plugin '{target}' failed to activate (state: {state}).",
                        "Check the host logs for activation errors; run 'furion diagnose --http <base-url> --plugin-id " + target + "' for details."));
                }
                else if (string.Equals(state, "installed", StringComparison.OrdinalIgnoreCase))
                {
                    findings.Add(new FurionDiagnosticFinding(
                        FurionDiagnoseCodes.PluginNotEnabled,
                        FurionDiagnosticSeverity.Info,
                        target,
                        $"Plugin '{target}' is installed but was never enabled (state: {state}).",
                        "Enable it with 'furion enable --id " + target + "' when it should serve traffic."));
                }
            }
        }).ConfigureAwait(false);
        AddManagementEvidenceGap(findings, pluginsRead, PluginsEndpoint);

        if (!string.IsNullOrWhiteSpace(pluginId))
        {
            var detailRead = await client.TryReadJsonAsync($"{PluginDetailEndpointPrefix}{Uri.EscapeDataString(pluginId)}", cancellationToken: cancellationToken, handle: document =>
            {
                if (document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty("identity", out var identity)
                    && identity.ValueKind == JsonValueKind.Object
                    && identity.TryGetProperty("failure", out var failure))
                {
                    var hasFailure = failure.ValueKind switch
                    {
                        JsonValueKind.Null or JsonValueKind.Undefined => false,
                        JsonValueKind.String => !string.IsNullOrEmpty(failure.GetString()),
                        _ => true
                    };
                    if (hasFailure)
                    {
                        var failureText = failure.ValueKind == JsonValueKind.String
                            ? failure.GetString()
                            : failure.GetRawText();
                        findings.Add(new FurionDiagnosticFinding(
                            FurionDiagnoseCodes.ActivationFailed,
                            FurionDiagnosticSeverity.Error,
                            pluginId,
                            $"Plugin '{pluginId}' failed to activate: {failureText}",
                            "Fix the cause above (missing entry type, unloadable dependency, or contract mismatch), repackage, then reinstall or re-enable the plugin."));
                    }
                }

                if (document.RootElement.ValueKind == JsonValueKind.Object
                    && document.RootElement.TryGetProperty("signature", out var signature)
                    && signature.ValueKind == JsonValueKind.Object
                    && signature.TryGetProperty("signed", out var signedNode)
                    && signedNode.ValueKind == JsonValueKind.False)
                {
                    findings.Add(new FurionDiagnosticFinding(
                        FurionDiagnoseCodes.UnsignedPackage,
                        FurionDiagnosticSeverity.Warning,
                        pluginId,
                        $"Plugin '{pluginId}' runs from an unsigned package.",
                        "Sign the package during 'furion pack' with --key-file and --signer, or confirm the development trust policy intentionally allows unsigned packages."));
                }
            }).ConfigureAwait(false);
            if (detailRead.Status is not HttpStatusCode.NotFound || !pluginsEndpointUsable || listedPluginFound)
            {
                AddManagementEvidenceGap(findings, detailRead, $"{PluginDetailEndpointPrefix}{Uri.EscapeDataString(pluginId)}");
            }
        }

        return (findings, residueReport);
    }

    /// <summary>
    /// 判断管理面残留报告是否给出了目标插件的明确干净证据
    /// </summary>
    /// <remarks>
    /// 目标插件的记录必须全部为 <c>clean</c>，且 <c>staleBackup</c> 为假。
    /// <c>leaks</c> 必须为空数组，<c>probes</c> 每项必须来源非空且为 <c>clean</c>。
    /// 其他情况返回假。
    /// </remarks>
    /// <param name="managementReport">管理面残留报告原文</param>
    /// <param name="pluginId">目标插件标识</param>
    /// <returns>存在明确干净证据时返回真</returns>
    internal static bool HasManagementCleanEvidence(string? managementReport, string? pluginId)
    {
        if (string.IsNullOrWhiteSpace(managementReport) || string.IsNullOrWhiteSpace(pluginId))
        {
            return false;
        }

        var text = managementReport.Length > 0 && managementReport[0] == '\uFEFF'
            ? managementReport[1..]
            : managementReport;
        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            var found = false;
            foreach (var row in document.RootElement.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object
                    || !string.Equals(ReadResidueString(row, "pluginId"), pluginId, StringComparison.Ordinal))
                {
                    continue;
                }

                found = true;
                if (!string.Equals(ReadResidueString(row, "status"), "clean", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                if (!row.TryGetProperty("staleBackup", out var staleBackup) || staleBackup.ValueKind != JsonValueKind.False)
                {
                    return false;
                }

                if (!row.TryGetProperty("leaks", out var leaks)
                    || leaks.ValueKind != JsonValueKind.Array
                    || leaks.GetArrayLength() != 0)
                {
                    return false;
                }

                if (!row.TryGetProperty("probes", out var probes) || probes.ValueKind != JsonValueKind.Array)
                {
                    return false;
                }

                foreach (var probe in probes.EnumerateArray())
                {
                    if (probe.ValueKind != JsonValueKind.Object
                        || string.IsNullOrWhiteSpace(ReadResidueString(probe, "source"))
                        || !string.Equals(ReadResidueString(probe, "status"), "clean", StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
            }

            return found;
        }
        catch (JsonException)
        {
        }

        return false;
    }

    /// <summary>
    /// 读取残留报告行里的字符串字段
    /// </summary>
    /// <param name="element">残留报告节点</param>
    /// <param name="property">字段名</param>
    /// <returns>字符串值，缺失或类型不符时为空</returns>
    private static string? ReadResidueString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    /// 读取残留报告行里已定位的持有源
    /// </summary>
    /// <param name="row">残留报告行</param>
    /// <returns>持有源明细</returns>
    private static List<ResidueLeakDetail> ReadResidueLeaks(JsonElement row)
    {
        var leaks = new List<ResidueLeakDetail>();
        if (!row.TryGetProperty("leaks", out var entries) || entries.ValueKind != JsonValueKind.Array)
        {
            return leaks;
        }

        foreach (var entry in entries.EnumerateArray())
        {
            if (entry.ValueKind == JsonValueKind.String)
            {
                if (entry.GetString() is { Length: > 0 } source)
                {
                    leaks.Add(new ResidueLeakDetail(source, null, null, null));
                }

                continue;
            }

            if (entry.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            int? retainedCount = null;
            if (entry.TryGetProperty("retainedCount", out var countValue)
                && countValue.ValueKind == JsonValueKind.Number
                && countValue.TryGetInt32(out var count))
            {
                retainedCount = count;
            }

            leaks.Add(new ResidueLeakDetail(
                ReadResidueString(entry, "source") ?? "unknown",
                retainedCount,
                ReadResidueString(entry, "detail"),
                ReadResidueString(entry, "recommendation")));
        }

        return leaks;
    }

    /// <summary>
    /// 把持有源明细追加到发现说明
    /// </summary>
    /// <param name="message">原始说明</param>
    /// <param name="leaks">持有源明细</param>
    /// <returns>带持有源明细的说明</returns>
    private static string WithLeakDetails(string message, IReadOnlyList<ResidueLeakDetail> leaks)
    {
        if (leaks.Count == 0)
        {
            return message;
        }

        var holders = new List<string>();
        foreach (var leak in leaks)
        {
            var holder = leak.Source;
            if (leak.RetainedCount is { } count)
            {
                holder += $" ({count} retained)";
            }

            if (!string.IsNullOrWhiteSpace(leak.Detail))
            {
                holder += ": " + leak.Detail;
            }

            holders.Add(holder);
        }

        return message + " Reported holders: " + string.Join("; ", holders) + ".";
    }

    /// <summary>
    /// 把持有源给出的修复建议追加到处置说明
    /// </summary>
    /// <param name="remediation">原始处置说明</param>
    /// <param name="leaks">持有源明细</param>
    /// <returns>带持有源修复建议的处置说明</returns>
    private static string WithLeakFixes(string remediation, IReadOnlyList<ResidueLeakDetail> leaks)
    {
        var fixes = leaks
            .Select(static leak => leak.Recommendation)
            .Where(static fix => !string.IsNullOrWhiteSpace(fix))
            .Select(static fix => fix!)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        return fixes.Length == 0 ? remediation : remediation + " Reported fixes: " + string.Join(" ", fixes);
    }

    /// <summary>
    /// 读取残留报告行里失败或未知的探针来源
    /// </summary>
    /// <param name="row">残留报告行</param>
    /// <returns>未完成探针的来源清单</returns>
    private static List<string> ReadIncompleteProbeSources(JsonElement row)
    {
        var sources = new List<string>();
        if (!row.TryGetProperty("probes", out var probes) || probes.ValueKind != JsonValueKind.Array)
        {
            return sources;
        }

        foreach (var probe in probes.EnumerateArray())
        {
            if (probe.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var status = ReadResidueString(probe, "status");
            if (status is not null
                && (string.Equals(status, "failed", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(status, "unknown", StringComparison.OrdinalIgnoreCase)))
            {
                sources.Add(ReadResidueString(probe, "source") ?? "unknown");
            }
        }

        return sources;
    }

    /// <summary>
    /// 管理面残留报告里的一条持有源明细
    /// </summary>
    /// <param name="Source">持有源标识</param>
    /// <param name="RetainedCount">仍持有的条目数量，无法读取时为空</param>
    /// <param name="Detail">可读细节，没有时为空</param>
    /// <param name="Recommendation">修复建议，没有时为空</param>
    private readonly record struct ResidueLeakDetail(string Source, int? RetainedCount, string? Detail, string? Recommendation);

    /// <summary>
    /// 登记管理面残留分类发现
    /// </summary>
    /// <param name="findings">诊断发现集合</param>
    /// <param name="root">残留报告根对象</param>
    /// <param name="property">分类字段名</param>
    /// <param name="code">发现码</param>
    /// <param name="severity">严重级</param>
    /// <param name="summary">命中原因短语</param>
    /// <param name="remediation">修复建议</param>
    private static void AddResidueCategory(List<FurionDiagnosticFinding> findings, JsonElement root, string property, string code,
        FurionDiagnosticSeverity severity, string summary, string remediation)
    {
        if (!root.TryGetProperty(property, out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var row in list.EnumerateArray())
        {
            var target = row.ValueKind == JsonValueKind.String
                ? row.GetString() ?? string.Empty
                : row.TryGetProperty("pluginId", out var pluginIdNode) ? pluginIdNode.GetString() ?? string.Empty : string.Empty;
            findings.Add(new FurionDiagnosticFinding(code, severity, target,
                "Plugin " + target + " " + summary + ".", remediation));
        }
    }

    /// <summary>
    /// 端点读不到时登记一条证据缺口
    /// </summary>
    /// <remarks>
    /// 读不到证据不能当成没有残留。
    /// 读失败与错误响应记为错误，路由不存在记为警告。
    /// </remarks>
    /// <param name="findings">诊断发现集合</param>
    /// <param name="read">端点读取结果</param>
    /// <param name="endpoint">端点路径</param>
    private static void AddManagementEvidenceGap(List<FurionDiagnosticFinding> findings, ManagementRead read, string endpoint)
    {
        if (read.Failure is { Length: > 0 } failure)
        {
            findings.Add(new FurionDiagnosticFinding(
                FurionDiagnoseCodes.ManagementUnreachable,
                FurionDiagnosticSeverity.Error,
                endpoint,
                $"The management endpoint '{endpoint}' could not be read: {failure}",
                "Check that --http points at the running host, then rerun with --token when the management surface requires authentication; zero residue cannot be concluded without this evidence."));
            return;
        }

        if (read.Status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            findings.Add(new FurionDiagnosticFinding(
                FurionDiagnoseCodes.ManagementUnauthorized,
                FurionDiagnosticSeverity.Error,
                endpoint,
                $"The management endpoint '{endpoint}' rejected the request with status {(int)read.Status!.Value}.",
                "Pass --token <bearer-token> or set FURION_TOKEN with a token that can read the management surface; zero residue cannot be concluded without this evidence."));
            return;
        }

        if (read.Status is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed)
        {
            findings.Add(new FurionDiagnosticFinding(
                FurionDiagnoseCodes.ManagementEndpointMissing,
                FurionDiagnosticSeverity.Warning,
                endpoint,
                $"The host did not expose the management endpoint '{endpoint}'.",
                "The host version may be older or newer than this tool, so that category was skipped; update the tool or the host to matching versions."));
            return;
        }

        if (read.Status is { } status && (int)status >= 400)
        {
            findings.Add(new FurionDiagnosticFinding(
                FurionDiagnoseCodes.ManagementUnreachable,
                FurionDiagnosticSeverity.Error,
                endpoint,
                $"The management endpoint '{endpoint}' responded with status {(int)status} instead of a usable payload.",
                "Inspect the host log for the failing management route, then rerun diagnose; zero residue cannot be concluded without this evidence."));
        }
    }

    /// <summary>
    /// 从装载上下文实例读取归属插件标识
    /// </summary>
    /// <remarks>
    /// 字段改名或读不到时返回空。
    /// </remarks>
    /// <param name="loadContextObject">装载上下文实例</param>
    /// <returns>插件标识，读不到时为空</returns>
    private static string? ReadPluginId(ClrObject loadContextObject)
    {
        var field = loadContextObject.Type?.GetFieldByName(LoadContextPluginIdFieldName);
        return field?.ReadString(loadContextObject.Address, interior: false);
    }
}
