// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;

namespace Furion.Plugins.Dependency;

/// <summary>
/// 插件依赖解析器
/// </summary>
/// <remarks>
/// 缺依赖不抛异常，记进缺失清单。
/// 安装顺序里被依赖的排在依赖方前面，未启用的依赖记进待启用清单。
/// </remarks>
internal static class FurionPluginDependencyResolver
{
    /// <summary>
    /// 依赖链深度上限
    /// </summary>
    private const int MaxDependencyDepth = 100_000;

    /// <summary>
    /// 规划安装
    /// </summary>
    /// <param name="manifest">待安装插件清单</param>
    /// <param name="find">按插件标识查找已安装插件</param>
    /// <returns>安装计划</returns>
    /// <exception cref="ArgumentNullException">插件清单或查找器为空时抛出</exception>
    /// <exception cref="FurionPluginDependencyException">循环、依赖自身或版本冲突时抛出</exception>
    public static FurionInstallPlan PlanInstall(FurionPluginManifest manifest, Func<string, FurionPluginRecord?> find)
        => PlanInstall(manifest, find, MaxDependencyDepth);

    /// <summary>
    /// 规划安装，可指定依赖链深度上限
    /// </summary>
    /// <param name="manifest">待安装插件清单</param>
    /// <param name="find">按插件标识查找已安装插件</param>
    /// <param name="maxDepth">依赖链深度上限</param>
    /// <returns>安装计划</returns>
    /// <exception cref="ArgumentNullException">插件清单或查找器为空时抛出</exception>
    /// <exception cref="FurionPluginDependencyException">循环、依赖自身、版本冲突或依赖链过深时抛出</exception>
    internal static FurionInstallPlan PlanInstall(FurionPluginManifest manifest, Func<string, FurionPluginRecord?> find,
        int maxDepth)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(find);
        var missing = new List<FurionPluginDependency>();
        var toEnable = new List<string>();
        var order = new List<string>();
        var visiting = new List<string>();
        var visited = new HashSet<string>(StringComparer.Ordinal);

        Visit(manifest.Id, manifest.Dependencies, find, missing, toEnable, order, visiting, visited, maxDepth);
        if (!order.Contains(manifest.Id))
        {
            order.Add(manifest.Id);
        }

        return new FurionInstallPlan { Missing = missing, ToEnable = toEnable, Order = order };
    }

    /// <summary>
    /// 规划卸载
    /// </summary>
    /// <param name="pluginId">待卸载插件标识</param>
    /// <param name="installed">全部已安装插件</param>
    /// <param name="cascade">级联卸载时为真</param>
    /// <returns>卸载计划</returns>
    /// <exception cref="ArgumentNullException">插件标识或已安装插件清单为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="FurionPluginDependencyException">不级联且存在反向依赖者时抛出</exception>
    public static FurionUninstallPlan PlanUninstall(string pluginId, IReadOnlyList<FurionPluginRecord> installed,
        bool cascade)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(installed);
        var dependents = FindDependents(pluginId, installed);
        if (!cascade && dependents.Count > 0)
        {
            throw FurionPluginDependencyException.BlockedBy(pluginId, dependents);
        }

        var order = new List<string>();
        CollectCascade(pluginId, installed, order, new HashSet<string>(StringComparer.Ordinal));
        return new FurionUninstallPlan { BlockedBy = dependents, Order = order };
    }

    /// <summary>
    /// 查找全部反向依赖者
    /// </summary>
    /// <param name="pluginId">被依赖的插件标识</param>
    /// <param name="installed">全部已安装插件</param>
    /// <returns>反向依赖者标识清单</returns>
    /// <exception cref="ArgumentNullException">插件标识或已安装插件清单为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public static IReadOnlyList<string> FindDependents(string pluginId, IReadOnlyList<FurionPluginRecord> installed)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(installed);
        return
        [
            .. installed
                .Where(record =>
                    record.PluginId != pluginId &&
                    record.Manifest.Dependencies.Any(dependency => dependency.Id == pluginId))
                .Select(record => record.PluginId)
                .OrderBy(id => id, StringComparer.Ordinal)
        ];
    }

    /// <summary>
    /// 按依赖拓扑排序
    /// </summary>
    /// <remarks>
    /// 依赖方排在供应方之后，无依赖关系时按安装时间与标识排序。
    /// </remarks>
    /// <param name="records">待排序插件</param>
    /// <returns>依赖在前的有序清单</returns>
    /// <exception cref="ArgumentNullException">待排序插件清单为空时抛出</exception>
    /// <exception cref="FurionPluginDependencyException">存在循环依赖时抛出</exception>
    public static IReadOnlyList<FurionPluginRecord> SortByDependencies(IReadOnlyList<FurionPluginRecord> records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var byId = records.ToDictionary(record => record.PluginId, StringComparer.Ordinal);
        var indegree = records.ToDictionary(record => record.PluginId, _ => 0, StringComparer.Ordinal);
        var adjacency =
            records.ToDictionary(record => record.PluginId, _ => new List<string>(), StringComparer.Ordinal);

        foreach (var record in records)
        {
            foreach (var dependency in record.Manifest.Dependencies)
            {
                var dependencyId = dependency.Id;
                if (dependencyId == FurionDefaults.BrainId || !byId.ContainsKey(dependencyId))
                {
                    continue;
                }

                adjacency[dependencyId].Add(record.PluginId);
                indegree[record.PluginId]++;
            }
        }

        var queue = new PriorityQueue<string, (DateTimeOffset InstalledAtUtc, string Id)>();
        foreach (var kv in indegree.Where(kv => kv.Value == 0))
        {
            queue.Enqueue(kv.Key, (byId[kv.Key].InstalledAtUtc, kv.Key));
        }

        var sorted = new List<FurionPluginRecord>();
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            sorted.Add(byId[id]);
            foreach (var next in adjacency[id])
            {
                if (--indegree[next] == 0)
                {
                    queue.Enqueue(next, (byId[next].InstalledAtUtc, next));
                }
            }
        }

        if (sorted.Count == records.Count)
        {
            return sorted;
        }

        var remaining = new HashSet<string>(indegree.Where(kv => kv.Value > 0).Select(kv => kv.Key),
            StringComparer.Ordinal);
        throw FurionPluginDependencyException.Cycle(FindCycle(remaining, adjacency));
    }

    /// <summary>
    /// 按依赖声明产出安装顺序
    /// </summary>
    /// <param name="ownerId">声明方插件标识</param>
    /// <param name="dependencies">依赖声明清单</param>
    /// <param name="find">按插件标识查找已安装插件</param>
    /// <param name="missing">缺失依赖收集器</param>
    /// <param name="toEnable">待启用依赖收集器</param>
    /// <param name="order">拓扑顺序收集器</param>
    /// <param name="visiting">访问栈，检测环路</param>
    /// <param name="visited">已访问节点集合</param>
    /// <param name="maxDepth">依赖链深度上限</param>
    /// <exception cref="FurionPluginDependencyException">依赖自身、循环依赖、版本冲突或依赖链过深时抛出</exception>
    private static void Visit(string ownerId, IReadOnlyList<FurionPluginDependency> dependencies,
        Func<string, FurionPluginRecord?> find, List<FurionPluginDependency> missing, List<string> toEnable,
        List<string> order, List<string> visiting, HashSet<string> visited, int maxDepth)
    {
        var stack = new Stack<VisitFrame>();
        stack.Push(new VisitFrame(ownerId, dependencies));
        while (stack.Count > 0)
        {
            var frame = stack.Peek();
            if (frame.Index >= frame.Dependencies.Count)
            {
                stack.Pop();
                if (stack.Count == 0)
                {
                    continue;
                }

                visiting.RemoveAt(visiting.Count - 1);
                visited.Add(frame.OwnerId);
                order.Add(frame.OwnerId);
                continue;
            }

            var dependency = frame.Dependencies[frame.Index++];
            if (dependency.Id == frame.OwnerId)
            {
                throw FurionPluginDependencyException.Self(frame.OwnerId);
            }

            if (dependency.Id == FurionDefaults.BrainId)
            {
                var assemblyVersion = typeof(IFurionPlugin).Assembly.GetName().Version!;
                var brainVersion = FurionSemanticVersion.Parse(assemblyVersion.Major + "." + assemblyVersion.Minor +
                                                               "." + assemblyVersion.Build);
                if (!dependency.IsSatisfiedBy(brainVersion))
                {
                    throw FurionPluginDependencyException.VersionMismatch(frame.OwnerId, dependency.ToString(),
                        dependency.ConstraintDescription, brainVersion.ToString());
                }

                continue;
            }

            var cycleIndex = visiting.IndexOf(dependency.Id);
            if (cycleIndex >= 0)
            {
                var cycle = visiting.Skip(cycleIndex).Append(dependency.Id).ToList();
                throw FurionPluginDependencyException.Cycle(cycle);
            }

            var record = find(dependency.Id);
            if (record is null)
            {
                if (missing.All(missingDependency => missingDependency.Id != dependency.Id))
                {
                    missing.Add(dependency);
                }

                continue;
            }

            var installedVersion = FurionSemanticVersion.TryParse(record.Manifest.Version, out var version)
                ? version
                : null;
            if (!dependency.IsSatisfiedBy(installedVersion))
            {
                throw FurionPluginDependencyException.VersionMismatch(frame.OwnerId, dependency.ToString(),
                    dependency.ConstraintDescription, record.Manifest.Version);
            }

            if (visited.Contains(dependency.Id))
            {
                continue;
            }

            if (visiting.Count >= maxDepth)
            {
                throw FurionPluginDependencyException.DepthExceeded(dependency.Id, maxDepth);
            }

            visiting.Add(dependency.Id);
            if (record.State is not FurionPluginState.Enabled && !toEnable.Contains(dependency.Id))
            {
                toEnable.Add(dependency.Id);
            }

            stack.Push(new VisitFrame(record.PluginId, record.Manifest.Dependencies));
        }
    }

    /// <summary>
    /// 依赖遍历帧
    /// </summary>
    /// <param name="ownerId">节点插件标识</param>
    /// <param name="dependencies">节点自己的依赖声明清单</param>
    private sealed class VisitFrame(string ownerId, IReadOnlyList<FurionPluginDependency> dependencies)
    {
        /// <summary>
        /// 节点插件标识
        /// </summary>
        public string OwnerId { get; } = ownerId;

        /// <summary>
        /// 节点自己的依赖声明清单
        /// </summary>
        public IReadOnlyList<FurionPluginDependency> Dependencies { get; } = dependencies;

        /// <summary>
        /// 下一个待展开的依赖下标
        /// </summary>
        public int Index { get; set; }
    }

    /// <summary>
    /// 级联收集卸载顺序
    /// </summary>
    /// <param name="pluginId">当前插件标识</param>
    /// <param name="installed">全部已安装插件</param>
    /// <param name="order">卸载顺序收集器</param>
    /// <param name="seen">已访问节点集合</param>
    private static void CollectCascade(string pluginId, IReadOnlyList<FurionPluginRecord> installed, List<string> order,
        HashSet<string> seen)
    {
        var stack = new Stack<(string PluginId, bool Expanded)>();
        stack.Push((pluginId, false));
        while (stack.Count > 0)
        {
            var (current, expanded) = stack.Pop();
            if (expanded)
            {
                order.Add(current);
                continue;
            }

            if (!seen.Add(current))
            {
                continue;
            }

            stack.Push((current, true));
            var dependents = FindDependents(current, installed);
            for (var index = dependents.Count - 1; index >= 0; index--)
            {
                stack.Push((dependents[index], false));
            }
        }
    }

    /// <summary>
    /// 在剩余节点中寻找环路
    /// </summary>
    /// <param name="remaining">拓扑排序后残留的节点集合</param>
    /// <param name="adjacency">依赖邻接表</param>
    /// <returns>环路路径，尾节点与首节点相同</returns>
    private static IReadOnlyList<string> FindCycle(HashSet<string> remaining,
        Dictionary<string, List<string>> adjacency)
    {
        var reverse = remaining.ToDictionary(node => node, _ => new List<string>(), StringComparer.Ordinal);
        foreach (var node in remaining)
        {
            foreach (var dependent in adjacency[node])
            {
                reverse[dependent].Add(node);
            }
        }

        var path = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var current = remaining.OrderBy(id => id, StringComparer.Ordinal).First();
        while (seen.Add(current))
        {
            path.Add(current);
            current = reverse[current][0];
        }

        return [.. path.Skip(path.IndexOf(current)), current];
    }
}
