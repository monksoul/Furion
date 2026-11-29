// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 按模块声明的先后依赖排出装配顺序
/// </summary>
/// <remarks>
/// 同层模块按类型全名排序，每次结果一致。
/// </remarks>
internal static class FurionModulePlanner
{
    /// <summary>
    /// 建立装配计划
    /// </summary>
    /// <remarks>
    /// 只排出顺序，不执行模块。
    /// </remarks>
    /// <param name="descriptors">模块描述符清单</param>
    /// <param name="ignoreMissingReferences">是否忽略对清单外模块的引用，默认假</param>
    /// <returns>按装配顺序排好的计划</returns>
    /// <exception cref="ArgumentNullException">描述符清单为空时抛出</exception>
    /// <exception cref="FurionModuleException">重复发现、自依赖、引用非模块或依赖成环时抛出</exception>
    public static FurionModulePlan Create(IReadOnlyList<FurionModuleDescriptor> descriptors,
        bool ignoreMissingReferences = false)
    {
        ArgumentNullException.ThrowIfNull(descriptors);
        var count = descriptors.Count;
        if (count == 0)
        {
            return new FurionModulePlan([], []);
        }

        var indexByType = new Dictionary<Type, int>(count);
        for (var index = 0; index < count; index++)
        {
            var descriptor = descriptors[index];
            if (!indexByType.TryAdd(descriptor.ModuleType, index))
            {
                throw FurionModuleException.Duplicate(descriptor.ModuleTypeName,
                    LocateDuplicateAssemblies(descriptors, descriptor.ModuleType));
            }

            if (descriptor.After.Contains(descriptor.ModuleType) || descriptor.Before.Contains(descriptor.ModuleType))
            {
                throw FurionModuleException.SelfDependency(descriptor.ModuleTypeName);
            }
        }

        var successors = new HashSet<int>[count];
        var indegrees = new int[count];
        for (var index = 0; index < count; index++)
        {
            successors[index] = [];
        }

        for (var index = 0; index < count; index++)
        {
            var descriptor = descriptors[index];
            CollectEdges(descriptor.After, index, after: true);
            CollectEdges(descriptor.Before, index, after: false);
        }

        void CollectEdges(Type[] referencedTypes, int moduleIndex, bool after)
        {
            foreach (var referenced in referencedTypes)
            {
                if (!indexByType.TryGetValue(referenced, out var referencedIndex))
                {
                    if (ignoreMissingReferences)
                    {
                        continue;
                    }

                    var declarationName =
                        after ? nameof(FurionModuleAttribute.After) : nameof(FurionModuleAttribute.Before);
                    throw FurionModuleException.Missing(descriptors[moduleIndex].ModuleTypeName, referenced.FullName!,
                        declarationName);
                }

                var from = after ? referencedIndex : moduleIndex;
                var to = after ? moduleIndex : referencedIndex;
                if (successors[from].Add(to))
                {
                    indegrees[to]++;
                }
            }
        }

        var sortedIndices = SortIndicesOnce(descriptors);
        var ranks = new int[count];
        for (var rank = 0; rank < count; rank++)
        {
            ranks[sortedIndices[rank]] = rank;
        }

        var adjacency = new int[count][];
        for (var index = 0; index < count; index++)
        {
            adjacency[index] = [.. successors[index]];
        }

        var order = new int[count];
        var placed = 0;
        var ready = new PriorityQueue<int, int>();
        for (var index = 0; index < count; index++)
        {
            if (indegrees[index] == 0)
            {
                ready.Enqueue(index, ranks[index]);
            }
        }

        while (ready.TryDequeue(out var node, out _))
        {
            order[placed++] = node;
            foreach (var successor in adjacency[node])
            {
                if (--indegrees[successor] == 0)
                {
                    ready.Enqueue(successor, ranks[successor]);
                }
            }
        }

        if (placed < count)
        {
            var remaining = ResolveRemaining(order, placed, count);
            var colors = new byte[count];
            var cycle = LocateCycle(sortedIndices, adjacency, remaining, colors);
            throw BuildCycleException(cycle!, descriptors);
        }

        var steps = new FurionModuleStep[count];
        var orderedDescriptors = new FurionModuleDescriptor[count];
        for (var position = 0; position < count; position++)
        {
            var descriptor = descriptors[order[position]];
            orderedDescriptors[position] = descriptor;
            steps[position] = new FurionModuleStep(position + 1, descriptor.ModuleTypeName, descriptor.AssemblyName,
                descriptor.PluginId, descriptor.Source, descriptor.AfterTypeNames, descriptor.BeforeTypeNames);
        }

        return new FurionModulePlan(steps, orderedDescriptors);
    }

    /// <summary>
    /// 按类型全名排序模块下标
    /// </summary>
    /// <remarks>
    /// 全名相同时按程序集简单名排。
    /// </remarks>
    /// <param name="descriptors">模块描述符清单</param>
    /// <returns>排序后的模块下标</returns>
    private static int[] SortIndicesOnce(IReadOnlyList<FurionModuleDescriptor> descriptors)
    {
        var count = descriptors.Count;
        var keys = new string[count];
        var indices = new int[count];
        for (var index = 0; index < count; index++)
        {
            var descriptor = descriptors[index];
            keys[index] = descriptor.ModuleTypeName + "|" + descriptor.AssemblyName;
            indices[index] = index;
        }

        Array.Sort(keys, indices, StringComparer.Ordinal);
        return indices;
    }

    /// <summary>
    /// 标记尚未排序的模块
    /// </summary>
    /// <param name="order">已排序的模块下标</param>
    /// <param name="placed">已排序的模块数</param>
    /// <param name="count">模块总数</param>
    /// <returns>剩余模块标记</returns>
    private static bool[] ResolveRemaining(int[] order, int placed, int count)
    {
        var remaining = new bool[count];
        for (var index = 0; index < count; index++)
        {
            remaining[index] = true;
        }

        for (var position = 0; position < placed; position++)
        {
            remaining[order[position]] = false;
        }

        return remaining;
    }

    /// <summary>
    /// 在剩余模块里定位环路
    /// </summary>
    /// <param name="sortedIndices">按类型全名排好序的模块下标</param>
    /// <param name="adjacency">邻接表</param>
    /// <param name="remaining">剩余模块标记</param>
    /// <param name="colors">三色标记，零未访问、一在栈、二已完成</param>
    /// <returns>环路链路，剩余模块无环时为空</returns>
    private static List<int>? LocateCycle(int[] sortedIndices, int[][] adjacency, bool[] remaining, byte[] colors)
    {
        List<int>? cycle = null;
        foreach (var start in sortedIndices)
        {
            if (!remaining[start] || colors[start] != 0)
            {
                continue;
            }

            cycle = FindCyclePath(start, adjacency, colors) ?? cycle;
        }

        return cycle;
    }

    /// <summary>
    /// 由环路链路构造环异常
    /// </summary>
    /// <param name="path">环路链路模块下标</param>
    /// <param name="descriptors">模块描述符清单</param>
    /// <returns>环异常</returns>
    private static FurionModuleException BuildCycleException(IReadOnlyList<int> path,
        IReadOnlyList<FurionModuleDescriptor> descriptors)
    {
        var moduleNames = new string[path.Count];
        var assemblyNames = new string[path.Count];
        for (var index = 0; index < path.Count; index++)
        {
            moduleNames[index] = descriptors[path[index]].ModuleTypeName;
            assemblyNames[index] = descriptors[path[index]].AssemblyName;
        }

        return FurionModuleException.Cycle(moduleNames, assemblyNames);
    }

    /// <summary>
    /// 在剩余模块里查找环路链路
    /// </summary>
    /// <param name="start">起点模块下标</param>
    /// <param name="adjacency">邻接表</param>
    /// <param name="colors">三色标记，零未访问、一在栈、二已完成</param>
    /// <returns>环路链路，起点到不了环时为空</returns>
    private static List<int>? FindCyclePath(int start, int[][] adjacency, byte[] colors)
    {
        var path = new List<int> { start };
        var nodes = new List<int> { start };
        var cursors = new List<int> { 0 };
        colors[start] = 1;
        while (nodes.Count > 0)
        {
            var top = nodes.Count - 1;
            var node = nodes[top];
            var cursor = cursors[top];
            if (cursor >= adjacency[node].Length)
            {
                colors[node] = 2;
                path.RemoveAt(path.Count - 1);
                nodes.RemoveAt(top);
                cursors.RemoveAt(top);
                continue;
            }

            cursors[top] = cursor + 1;
            var successor = adjacency[node][cursor];
            switch (colors[successor])
            {
                case 2:
                    continue;
                case 1:
                    {
                        var offset = path.IndexOf(successor);
                        return offset < 0 ? null : path.GetRange(offset, path.Count - offset);
                    }
            }

            colors[successor] = 1;
            path.Add(successor);
            nodes.Add(successor);
            cursors.Add(0);
        }

        return null;
    }

    /// <summary>
    /// 定位重复发现所在程序集
    /// </summary>
    /// <param name="descriptors">模块描述符清单</param>
    /// <param name="moduleType">重复发现的模块类型</param>
    /// <returns>重复发现所在程序集简单名</returns>
    private static IReadOnlyList<string> LocateDuplicateAssemblies(IReadOnlyList<FurionModuleDescriptor> descriptors,
        Type moduleType)
    {
        var assemblies = new List<string>();
        foreach (var descriptor in descriptors)
        {
            if (descriptor.ModuleType == moduleType)
            {
                assemblies.Add(descriptor.AssemblyName);
            }
        }

        return assemblies;
    }
}
