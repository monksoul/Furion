// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events;
using Furion.Plugins.Registry.Events;
using Furion.Sandbox.Models;
using Microsoft.Extensions.Logging;
using System.Text;
using System.Text.Json;

namespace Furion.Sandbox.Settings;

/// <summary>
/// 应用工作区设置的落盘存储
/// </summary>
/// <remarks>
/// 设置以 JSON 写在插件数据目录的 <c>app-settings.json</c>。
/// 写入先落临时文件再原子替换，读写在同一把锁里串行。
/// 插件卸载时把它从置顶与全部分组里摘掉，摘空的分组一并删除。
/// </remarks>
public sealed class FurionSandboxAppSettingsStore
{
    /// <summary>
    /// 设置文件名
    /// </summary>
    public const string FileName = "app-settings.json";

    /// <summary>
    /// 分组数上限
    /// </summary>
    public const int MaxGroups = 50;

    /// <summary>
    /// 分组名最大字符数
    /// </summary>
    public const int MaxGroupNameLength = 64;

    /// <summary>
    /// 菜单项别名最大字符数
    /// </summary>
    public const int MaxAliasLength = 64;

    /// <summary>
    /// 单个分组里的插件数上限
    /// </summary>
    public const int MaxPluginsPerGroup = 500;

    /// <summary>
    /// 置顶插件数上限
    /// </summary>
    public const int MaxPinned = 500;

    /// <summary>
    /// 序列化选项
    /// </summary>
    private static readonly JsonSerializerOptions s_jsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>
    /// 读写锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 设置文件完整路径
    /// </summary>
    private readonly string _path;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionSandboxAppSettingsStore>? _logger;

    /// <summary>
    /// 初始化应用设置存储
    /// </summary>
    /// <param name="dataPath">插件数据目录</param>
    /// <param name="logger">日志记录器，默认空时不记录读写失败</param>
    /// <exception cref="ArgumentNullException">目录为 null 时抛出</exception>
    /// <exception cref="ArgumentException">目录为空或只含空白时抛出</exception>
    public FurionSandboxAppSettingsStore(string dataPath, ILogger<FurionSandboxAppSettingsStore>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataPath);
        _path = Path.Combine(dataPath, FileName);
        _logger = logger;
    }

    /// <summary>
    /// 读取当前设置
    /// </summary>
    /// <remarks>
    /// 文件不存在、不可读或内容非法时返回空设置。
    /// </remarks>
    /// <returns>应用设置</returns>
    public FurionSandboxAppSettings Read()
    {
        lock (_sync)
        {
            return ReadUnsafe();
        }
    }

    /// <summary>
    /// 整体保存设置
    /// </summary>
    /// <param name="settings">待保存的设置</param>
    /// <returns>规范化后实际生效的设置</returns>
    /// <exception cref="ArgumentNullException">设置为 null 时抛出</exception>
    /// <exception cref="ArgumentException">置顶、分组、未归组或别名非法、数量超限时抛出</exception>
    /// <exception cref="InvalidOperationException">设置文件不可写时抛出</exception>
    public FurionSandboxAppSettings Save(FurionSandboxAppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var normalized = Normalize(settings);
        lock (_sync)
        {
            Persist(normalized);
        }

        return normalized;
    }

    /// <summary>
    /// 订阅插件卸载事件并同步摘掉已卸载插件
    /// </summary>
    /// <param name="eventBus">事件总线</param>
    /// <param name="ownerPluginId">订阅归属的插件标识</param>
    /// <returns>取消订阅句柄</returns>
    /// <exception cref="ArgumentNullException">事件总线为 null 时抛出</exception>
    /// <exception cref="ArgumentException">归属插件标识为空或只含空白时抛出</exception>
    public IDisposable SubscribeUninstall(IFurionEventBus eventBus, string ownerPluginId)
    {
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentException.ThrowIfNullOrWhiteSpace(ownerPluginId);
        return eventBus.Subscribe<FurionPluginUninstalledEvent>(
            (uninstalled, _) =>
            {
                RemovePlugin(uninstalled.PluginId);
                return Task.CompletedTask;
            },
            ownerPluginId);
    }

    /// <summary>
    /// 把插件从置顶、分组、未归组顺序与别名里摘掉
    /// </summary>
    /// <remarks>
    /// 摘空的分组一并删除，设置没有变化时不写盘。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>设置是否发生变化</returns>
    /// <exception cref="InvalidOperationException">设置文件不可写时抛出</exception>
    public bool RemovePlugin(string pluginId)
    {
        if (string.IsNullOrWhiteSpace(pluginId))
        {
            return false;
        }

        lock (_sync)
        {
            var current = ReadUnsafe();
            var present = current.PinnedPluginIds.Contains(pluginId, StringComparer.Ordinal) ||
                current.UngroupedPluginIds.Contains(pluginId, StringComparer.Ordinal) ||
                current.Aliases.ContainsKey(pluginId) ||
                current.Groups.Any(group => group.PluginIds.Contains(pluginId, StringComparer.Ordinal));
            if (!present)
            {
                return false;
            }

            var pinned = current.PinnedPluginIds.Where(id => !string.Equals(id, pluginId, StringComparison.Ordinal)).ToArray();
            var ungrouped = current.UngroupedPluginIds.Where(id => !string.Equals(id, pluginId, StringComparison.Ordinal)).ToArray();
            var aliases = current.Aliases
                .Where(pair => !string.Equals(pair.Key, pluginId, StringComparison.Ordinal))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            var groups = current.Groups
                .Select(group => group with { PluginIds = [.. group.PluginIds.Where(id => !string.Equals(id, pluginId, StringComparison.Ordinal))] })
                .Where(group => group.PluginIds.Count > 0)
                .ToArray();
            Persist(new FurionSandboxAppSettings(pinned, groups, ungrouped, aliases));
            return true;
        }
    }

    /// <summary>
    /// 读取当前设置
    /// </summary>
    /// <remarks>
    /// 调用前需持有锁。
    /// 文件不存在、不可读或内容非法时返回空设置。
    /// </remarks>
    /// <returns>应用设置</returns>
    private FurionSandboxAppSettings ReadUnsafe()
    {
        if (!File.Exists(_path))
        {
            return Empty();
        }

        try
        {
            var stored = JsonSerializer.Deserialize<FurionSandboxAppSettings>(File.ReadAllText(_path, Encoding.UTF8), s_jsonOptions);
            return stored is null ? Empty() : Normalize(stored);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            _logger?.LogError(exception, "The sandbox application settings at {SettingsPath} could not be read; the console falls back to empty settings.", _path);
            return Empty();
        }
    }

    /// <summary>
    /// 校验并规范化一份设置
    /// </summary>
    /// <remarks>
    /// 分组名去首尾空白，同一插件只留在最先出现的分组里，空分组丢弃。
    /// 未归组顺序只保留没被任何分组占用的插件，别名只保留非空值。
    /// 置顶、分组、未归组与别名的有效数量超限时拒绝。
    /// </remarks>
    /// <param name="settings">待规范化的设置</param>
    /// <returns>规范化后的设置</returns>
    /// <exception cref="ArgumentException">置顶、分组、未归组或别名非法、数量超限时抛出</exception>
    private static FurionSandboxAppSettings Normalize(FurionSandboxAppSettings settings)
    {
        var pinnedIds = Distinct(settings.PinnedPluginIds);
        if (pinnedIds.Count > MaxPinned)
        {
            throw new ArgumentException($"The application menu supports at most {MaxPinned} pinned plugins.", nameof(FurionSandboxAppSettings.PinnedPluginIds));
        }

        var sourceGroups = settings.Groups ?? [];
        if (sourceGroups.Count > MaxGroups)
        {
            throw new ArgumentException($"The application menu supports at most {MaxGroups} groups.", nameof(FurionSandboxAppSettings.Groups));
        }

        var assigned = new HashSet<string>(StringComparer.Ordinal);
        var groups = new List<FurionSandboxAppMenuGroup>(sourceGroups.Count);
        foreach (var group in sourceGroups)
        {
            var name = group.Name?.Trim() ?? string.Empty;
            if (name.Length == 0 || name.Length > MaxGroupNameLength)
            {
                throw new ArgumentException($"A menu group name must contain 1 to {MaxGroupNameLength} characters.", nameof(FurionSandboxAppSettings.Groups));
            }

            var pluginIds = Distinct(group.PluginIds)
                .Where(id => assigned.Add(id))
                .ToArray();
            if (pluginIds.Length > MaxPluginsPerGroup)
            {
                throw new ArgumentException($"A menu group supports at most {MaxPluginsPerGroup} plugins.", nameof(FurionSandboxAppSettings.Groups));
            }

            if (pluginIds.Length == 0)
            {
                continue;
            }

            groups.Add(new FurionSandboxAppMenuGroup(name, pluginIds));
        }

        var ungrouped = Distinct(settings.UngroupedPluginIds)
            .Where(id => !assigned.Contains(id))
            .ToArray();
        if (ungrouped.Length > MaxPluginsPerGroup)
        {
            throw new ArgumentException($"The application menu supports at most {MaxPluginsPerGroup} ungrouped plugins.", nameof(FurionSandboxAppSettings.UngroupedPluginIds));
        }

        var aliases = NormalizeAliases(settings.Aliases);
        return new FurionSandboxAppSettings(pinnedIds, groups, ungrouped, aliases);
    }

    /// <summary>
    /// 规范化菜单项别名
    /// </summary>
    /// <remarks>
    /// 键与值都去首尾空白，空白值丢弃，键重复时保留最先出现的一项。
    /// 有效别名超过上限时拒绝。
    /// </remarks>
    /// <param name="aliases">原始别名表，可为空</param>
    /// <returns>规范化后的别名表</returns>
    /// <exception cref="ArgumentException">别名超长或数量超限时抛出</exception>
    private static IReadOnlyDictionary<string, string> NormalizeAliases(IReadOnlyDictionary<string, string>? aliases)
    {
        var normalized = new Dictionary<string, string>(StringComparer.Ordinal);
        if (aliases is null)
        {
            return normalized;
        }

        foreach (var pair in aliases)
        {
            var key = pair.Key?.Trim() ?? string.Empty;
            var value = pair.Value?.Trim() ?? string.Empty;
            if (key.Length == 0 || value.Length == 0)
            {
                continue;
            }

            if (value.Length > MaxAliasLength)
            {
                throw new ArgumentException($"A menu alias must contain 1 to {MaxAliasLength} characters.", nameof(FurionSandboxAppSettings.Aliases));
            }

            if (!normalized.TryAdd(key, value))
            {
                continue;
            }

            if (normalized.Count > MaxPluginsPerGroup)
            {
                throw new ArgumentException($"The application menu supports at most {MaxPluginsPerGroup} aliases.", nameof(FurionSandboxAppSettings.Aliases));
            }
        }

        return normalized;
    }

    /// <summary>
    /// 去重并丢掉空白标识
    /// </summary>
    /// <param name="values">原始标识清单，可为空</param>
    /// <returns>去重后的标识清单</returns>
    private static IReadOnlyList<string> Distinct(IReadOnlyList<string>? values)
    {
        if (values is null)
        {
            return [];
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        return values.Where(value => !string.IsNullOrWhiteSpace(value) && seen.Add(value)).ToArray();
    }

    /// <summary>
    /// 空设置
    /// </summary>
    /// <returns>没有置顶、分组、未归组顺序与别名的设置</returns>
    private static FurionSandboxAppSettings Empty() => new([], [], [], new Dictionary<string, string>(StringComparer.Ordinal));

    /// <summary>
    /// 原子写盘
    /// </summary>
    /// <remarks>
    /// 调用前需持有锁。
    /// </remarks>
    /// <param name="settings">待写盘的设置</param>
    /// <exception cref="InvalidOperationException">设置文件不可写时抛出</exception>
    private void Persist(FurionSandboxAppSettings settings)
    {
        var directory = Path.GetDirectoryName(_path);
        var temporary = _path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            if (!string.IsNullOrEmpty(directory))
            {
                _ = Directory.CreateDirectory(directory);
            }

            File.WriteAllText(temporary, JsonSerializer.Serialize(settings, s_jsonOptions), Encoding.UTF8);
            File.Move(temporary, _path, overwrite: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            TryDelete(temporary);
            _logger?.LogError(exception, "The sandbox application settings at {SettingsPath} could not be written.", _path);
            throw new InvalidOperationException($"The sandbox application settings at {_path} could not be written.", exception);
        }
    }

    /// <summary>
    /// 删除临时文件，失败时忽略
    /// </summary>
    /// <param name="path">临时文件路径</param>
    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _ = exception;
        }
    }
}
