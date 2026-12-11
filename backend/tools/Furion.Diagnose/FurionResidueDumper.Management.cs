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
    /// <param name="pluginId">聚焦的插件标识，传入时额外拉取这个插件详情</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>诊断发现列表</returns>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public static async Task<IReadOnlyList<FurionDiagnosticFinding>> TryFetchManagementFindingsAsync(
        string? httpBase,
        string? bearerToken,
        string? pluginId,
        CancellationToken cancellationToken = default)
    {
        var findings = new List<FurionDiagnosticFinding>();
        if (string.IsNullOrWhiteSpace(httpBase))
        {
            return findings;
        }

        using var client = new ToolManagementClient(httpBase, bearerToken, TimeSpan.FromSeconds(5));

        var residueRead = await client.TryReadJsonAsync(ResidueEndpoint, cancellationToken: cancellationToken, handle: document =>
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
                var status = row.TryGetProperty("status", out var statusNode) ? statusNode.GetString() : null;
                switch (status)
                {
                    case "leak-suspected":
                        findings.Add(new FurionDiagnosticFinding(
                            FurionDiagnoseCodes.ResidueLeakSuspected,
                            FurionDiagnosticSeverity.Error,
                            target,
                            $"The host marked plugin '{target}' as leak-suspected after unload.",
                            "Restart the host to release its load contexts, then rerun diagnosis; keep the dump to inspect the GC root chains."));
                        break;
                    case "restart-pending":
                        findings.Add(new FurionDiagnosticFinding(
                            FurionDiagnoseCodes.ResidueRestartPending,
                            FurionDiagnosticSeverity.Warning,
                            target,
                            $"Plugin '{target}' was unloaded but its load context releases only on host restart.",
                            "Run 'furion restart --http <base-url>' or restart the host; unloading again without a restart will not release it."));
                        break;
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

        var pluginsRead = await client.TryReadJsonAsync(PluginsEndpoint, cancellationToken: cancellationToken, handle: document =>
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("items", out var items)
                || items.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            foreach (var row in items.EnumerateArray())
            {
                var target = row.TryGetProperty("pluginId", out var pluginIdNode) ? pluginIdNode.GetString() ?? string.Empty : string.Empty;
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
            AddManagementEvidenceGap(findings, detailRead, $"{PluginDetailEndpointPrefix}{Uri.EscapeDataString(pluginId)}");
        }

        return findings;
    }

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
