// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using System.Globalization;

namespace Furion.Benchmarks.Plugins;

/// <summary>
/// 千插件端点表的登记与查找基准
/// </summary>
/// <remarks>
/// 在同一个数据源上登记一千个插件端点，测量快照枚举与按方法/模板查找成本。
/// </remarks>
[MemoryDiagnoser]
public class PluginRoutingScaleBenchmarks
{
    /// <summary>
    /// 端点数量
    /// </summary>
    private const int EndpointCount = 1_000;

    /// <summary>
    /// 被测数据源
    /// </summary>
    private FurionPluginEndpointDataSource _source = null!;

    /// <summary>
    /// 构建千端点数据源
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _source = new FurionPluginEndpointDataSource();
        for (var index = 0; index < EndpointCount; index++)
        {
            var pluginId = "scale-" + index.ToString("D4", CultureInfo.InvariantCulture);
            var pattern = RoutePatternFactory.Parse("/furion/" + pluginId + "/route");
            _source.Add(new RouteEndpoint(static _ => Task.CompletedTask, pattern, order: 0,
                new EndpointMetadataCollection(new FurionPluginEndpointMetadata(pluginId, Anonymous: true)),
                pluginId));
        }
    }

    /// <summary>
    /// 枚举端点快照
    /// </summary>
    /// <returns>端点数量</returns>
    [Benchmark]
    public int EnumerateSnapshot() => _source.Endpoints.Count;

    /// <summary>
    /// 在千端点表中查找一个端点
    /// </summary>
    /// <returns>找到时为真</returns>
    [Benchmark]
    public bool LookupEndpointInThousandEndpointTable() => _source.HasEndpoint("GET", "/furion/scale-0999/route");

    /// <summary>
    /// 释放数据源
    /// </summary>
    [GlobalCleanup]
    public void Cleanup() => _source.Dispose();
}
