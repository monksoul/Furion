// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry.Events;
using System.Globalization;

namespace Furion.Web.Frontend;

/// <summary>
/// 前端脚本注入目录
/// </summary>
/// <remarks>
/// 合并配置节、宿主提供者与插件提供者的脚本。
/// 配置重载与插件启停后，下一次页面响应按最新脚本注入。
/// </remarks>
internal sealed class FurionFrontendScriptCatalog : IDisposable
{
    /// <summary>
    /// 宿主配置
    /// </summary>
    private readonly IConfiguration? _configuration;

    /// <summary>
    /// 宿主服务提供器
    /// </summary>
    private readonly IServiceProvider? _services;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger? _logger;

    /// <summary>
    /// 贡献清单与版本号的同步锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 按插件归属的脚本贡献
    /// </summary>
    private readonly List<PluginContribution> _contributions = [];

    /// <summary>
    /// 当前内容代次号
    /// </summary>
    private long _generation;

    /// <summary>
    /// 当前快照
    /// </summary>
    private volatile Snapshot? _snapshot;

    /// <summary>
    /// 配置重载订阅
    /// </summary>
    private readonly IDisposable? _reloadRegistration;

    /// <summary>
    /// 初始化前端脚本注入目录
    /// </summary>
    /// <param name="configuration">宿主配置，默认空时不读配置节</param>
    /// <param name="eventBus">事件总线，默认空时不订阅插件启停事件</param>
    /// <param name="services">宿主服务提供器，默认空时不发现宿主提供者</param>
    /// <param name="logger">日志记录器，默认空时不记非法项</param>
    public FurionFrontendScriptCatalog(IConfiguration? configuration, IFurionEventBus? eventBus,
        IServiceProvider? services = null, ILogger<FurionFrontendScriptCatalog>? logger = null)
    {
        _configuration = configuration;
        _services = services;
        _logger = logger;
        if (configuration is not null)
        {
            _reloadRegistration = ChangeToken.OnChange(configuration.GetReloadToken, Invalidate);
        }

        if (eventBus is not null)
        {
            FurionOwnedEventSubscription.Subscribe<FurionPluginDeactivatedEvent>(eventBus, (e, _) =>
            {
                Remove(e.PluginId);
                return Task.CompletedTask;
            }, FurionDefaults.BrainId);
            FurionOwnedEventSubscription.Subscribe<FurionPluginUninstalledEvent>(eventBus, (e, _) =>
            {
                Remove(e.PluginId);
                return Task.CompletedTask;
            }, FurionDefaults.BrainId);
        }
    }

    /// <summary>
    /// 当前快照版本号
    /// </summary>
    internal long Version => GetSnapshot().Generation;

    /// <summary>
    /// 取指定插件页面应注入的脚本
    /// </summary>
    /// <param name="pluginId">页面所属插件标识，空时只取全局脚本</param>
    /// <param name="version">快照版本号</param>
    /// <returns>按生效顺序排列的脚本清单</returns>
    internal IReadOnlyList<FurionFrontendScript> GetScripts(string? pluginId, out long version)
    {
        var snapshot = GetSnapshot();
        version = snapshot.Generation;
        if (snapshot.Entries.Count == 0)
        {
            return [];
        }

        List<FurionFrontendScript>? matched = null;
        foreach (var entry in snapshot.Entries)
        {
            if (entry.TargetPluginId is not null
                && (pluginId is null || !string.Equals(entry.TargetPluginId, pluginId, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            (matched ??= []).Add(entry.Script);
        }

        return matched is null ? [] : matched.ToArray();
    }

    /// <summary>
    /// 登记插件提供的脚本
    /// </summary>
    /// <param name="pluginId">贡献插件标识</param>
    /// <param name="scripts">脚本清单，可为空</param>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    internal void Collect(string pluginId, IReadOnlyList<FurionFrontendScript>? scripts)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        if (scripts is null || scripts.Count == 0)
        {
            Remove(pluginId);
            return;
        }

        var normalized = new List<FurionFrontendScript>(scripts.Count);
        var total = 0;
        for (var index = 0; index < scripts.Count; index++)
        {
            if (!FurionFrontendScriptRules.TryNormalize(scripts[index], out var item))
            {
                _logger?.LogWarning(
                    "Frontend script contribution from plugin {PluginId} at index {Index} is invalid and was skipped.",
                    pluginId, index);
                continue;
            }

            if (normalized.Count >= FurionDefaults.MaxFrontendScripts
                || total + item.Content.Length > FurionDefaults.MaxFrontendScriptsTotalLength)
            {
                _logger?.LogWarning(
                    "Frontend script contribution from plugin {PluginId} exceeds the configured limits; the remaining items were skipped.",
                    pluginId);
                break;
            }

            total += item.Content.Length;
            normalized.Add(item);
        }

        if (normalized.Count == 0)
        {
            Remove(pluginId);
            return;
        }

        lock (_sync)
        {
            var index = _contributions.FindIndex(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal));
            var contribution = new PluginContribution(pluginId, normalized);
            if (index >= 0)
            {
                _contributions[index] = contribution;
            }
            else
            {
                _contributions.Add(contribution);
            }

            _generation++;
        }
    }

    /// <summary>
    /// 移除插件提供的脚本
    /// </summary>
    /// <param name="pluginId">贡献插件标识</param>
    internal void Remove(string pluginId)
    {
        if (string.IsNullOrWhiteSpace(pluginId))
        {
            return;
        }

        lock (_sync)
        {
            var index = _contributions.FindIndex(entry => string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal));
            if (index < 0)
            {
                return;
            }

            _contributions.RemoveAt(index);
            _generation++;
        }
    }

    /// <summary>
    /// 读取配置节里的脚本
    /// </summary>
    /// <remarks>
    /// 子键按数字下标排序，非法项跳过并记警告。
    /// </remarks>
    /// <param name="configuration">宿主配置，可为空</param>
    /// <param name="logger">日志记录器，可为空</param>
    /// <returns>配置节里有效的脚本清单</returns>
    internal static IReadOnlyList<FurionFrontendScript> ReadConfiguredScripts(IConfiguration? configuration, ILogger? logger)
    {
        if (configuration is null)
        {
            return [];
        }

        var section = configuration.GetSection(FurionDefaults.FrontendScriptsConfigurationSection);
        if (!section.Exists())
        {
            return [];
        }

        var children = new List<(IConfigurationSection Child, int Index)>();
        foreach (var child in section.GetChildren())
        {
            if (int.TryParse(child.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var index))
            {
                children.Add((child, index));
            }
        }

        children.Sort(static (left, right) => left.Index.CompareTo(right.Index));
        var scripts = new List<FurionFrontendScript>();
        var total = 0;
        foreach (var item in children)
        {
            var child = item.Child;
            var placement = ParsePlacement(child["placement"]);
            var candidate = new FurionFrontendScript(child["content"] ?? string.Empty, placement ?? FurionFrontendScriptPlacement.Head, child["target"], child["title"]);
            if (placement is null || !FurionFrontendScriptRules.TryNormalize(candidate, out var normalized))
            {
                logger?.LogWarning(
                    "Frontend script configuration entry {Entry} is invalid and was skipped.",
                    FurionDefaults.FrontendScriptsConfigurationSection + ":" + child.Key);
                continue;
            }

            if (scripts.Count >= FurionDefaults.MaxFrontendScripts
                || total + normalized.Content.Length > FurionDefaults.MaxFrontendScriptsTotalLength)
            {
                logger?.LogWarning(
                    "Frontend script configuration exceeds the allowed limits; entries after {Entry} were skipped.",
                    FurionDefaults.FrontendScriptsConfigurationSection + ":" + child.Key);
                break;
            }

            total += normalized.Content.Length;
            scripts.Add(normalized);
        }

        return scripts;
    }

    /// <summary>
    /// 把配置文本解析为插入位置
    /// </summary>
    /// <param name="text">配置文本，可为空</param>
    /// <returns>插入位置，未填写时为 Head，非法时为空</returns>
    private static FurionFrontendScriptPlacement? ParsePlacement(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return FurionFrontendScriptPlacement.Head;
        }

        return text.Trim().ToLowerInvariant() switch
        {
            "head" => FurionFrontendScriptPlacement.Head,
            "body" => FurionFrontendScriptPlacement.Body,
            _ => null,
        };
    }

    /// <summary>
    /// 配置重载时让快照失效
    /// </summary>
    private void Invalidate()
    {
        lock (_sync)
        {
            _generation++;
        }
    }

    /// <summary>
    /// 取当前不可变快照
    /// </summary>
    /// <returns>当前快照</returns>
    private Snapshot GetSnapshot()
    {
        var generation = Volatile.Read(ref _generation);
        var snapshot = _snapshot;
        if (snapshot is not null && snapshot.Generation == generation)
        {
            return snapshot;
        }

        lock (_sync)
        {
            if (_snapshot is { } existing && existing.Generation == _generation)
            {
                return existing;
            }

            var built = Build(_generation);
            _snapshot = built;
            return built;
        }
    }

    /// <summary>
    /// 构造快照
    /// </summary>
    /// <param name="generation">代次号</param>
    /// <returns>新快照</returns>
    private Snapshot Build(long generation)
    {
        var entries = new List<Entry>();
        var total = 0;
        foreach (var script in ReadConfiguredScripts(_configuration, _logger))
        {
            AddEntry(entries, script, ref total);
        }

        if (_services is not null)
        {
            IFurionFrontendScriptProvider[] providers;
            try
            {
                providers = _services.GetServices<IFurionFrontendScriptProvider>().ToArray();
            }
            catch (Exception exception)
            {
                _logger?.LogWarning(exception, "Resolving host frontend script providers failed; their scripts were skipped.");
                providers = [];
            }

            foreach (var provider in providers)
            {
                AppendProvider(entries, provider, ref total);
            }
        }

        foreach (var contribution in _contributions)
        {
            foreach (var script in contribution.Scripts)
            {
                AddEntry(entries, script, ref total);
            }
        }

        return new Snapshot(generation, [.. entries]);
    }

    /// <summary>
    /// 追加一个宿主提供者的脚本
    /// </summary>
    /// <param name="entries">当前条目清单</param>
    /// <param name="provider">脚本提供者</param>
    /// <param name="total">当前内容总字符数</param>
    private void AppendProvider(List<Entry> entries, IFurionFrontendScriptProvider provider, ref int total)
    {
        IReadOnlyList<FurionFrontendScript> scripts;
        try
        {
            scripts = provider.GetScripts() ?? [];
        }
        catch (Exception exception)
        {
            _logger?.LogWarning(exception, "Reading frontend scripts from provider {ProviderType} failed; its scripts were skipped.", provider.GetType().FullName ?? provider.GetType().Name);
            return;
        }

        for (var index = 0; index < scripts.Count; index++)
        {
            if (!FurionFrontendScriptRules.TryNormalize(scripts[index], out var normalized))
            {
                _logger?.LogWarning(
                    "Frontend script provider {ProviderType} returned an invalid script at index {Index}; it was skipped.",
                    provider.GetType().FullName ?? provider.GetType().Name, index);
                continue;
            }

            AddEntry(entries, normalized, ref total);
        }
    }

    /// <summary>
    /// 追加一条脚本条目
    /// </summary>
    /// <param name="entries">当前条目清单</param>
    /// <param name="script">脚本注入项</param>
    /// <param name="total">当前内容总字符数</param>
    private void AddEntry(List<Entry> entries, FurionFrontendScript script, ref int total)
    {
        if (entries.Count >= FurionDefaults.MaxFrontendScripts
            || total + script.Content.Length > FurionDefaults.MaxFrontendScriptsTotalLength)
        {
            _logger?.LogWarning("Frontend script entries exceed the allowed limits; the remaining items were skipped.");
            return;
        }

        total += script.Content.Length;
        entries.Add(new Entry(script.TargetPluginId, script));
    }

    /// <inheritdoc />
    public void Dispose() => _reloadRegistration?.Dispose();

    /// <summary>
    /// 单个插件的脚本贡献
    /// </summary>
    /// <param name="PluginId">贡献插件标识</param>
    /// <param name="Scripts">规范化后的脚本清单</param>
    private sealed record PluginContribution(string PluginId, IReadOnlyList<FurionFrontendScript> Scripts);

    /// <summary>
    /// 快照里的一条脚本与目标插件
    /// </summary>
    /// <param name="TargetPluginId">目标插件标识，空表示全局</param>
    /// <param name="Script">脚本注入项</param>
    private sealed record Entry(string? TargetPluginId, FurionFrontendScript Script);

    /// <summary>
    /// 不可变脚本快照
    /// </summary>
    /// <param name="Generation">代次号</param>
    /// <param name="Entries">全部脚本条目</param>
    private sealed record Snapshot(long Generation, IReadOnlyList<Entry> Entries);
}
