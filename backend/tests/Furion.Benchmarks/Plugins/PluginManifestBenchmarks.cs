// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Plugins.Manifest;

namespace Furion.Benchmarks.Plugins;

/// <summary>
/// 插件清单解析基准，测把清单文本解析成清单对象要多久
/// </summary>
/// <remarks>
/// 清单指插件包里描述自身信息的 JSON 文件，写清标识、版本、入口与端点。
/// 基准直接解析一段写死的完整清单文本，不含文件读取。
/// 清单里声明了依赖、联系方式和两个端点，覆盖大多数字段。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class PluginManifestBenchmarks
{
    /// <summary>
    /// 基准用的完整清单文本
    /// </summary>
    private const string ManifestText = """
    {
      "id": "acme-bench-plugin",
      "name": "Acme Bench Plugin",
      "version": "2.4.1",
      "description": "Benchmark manifest with the full declared surface.",
      "author": "Acme",
      "company": "Acme Ltd",
      "contact": { "email": "dev@acme.example" },
      "license": "MIT",
      "entry": "Acme.Bench.Plugin.dll",
      "dependencies": ["furion-identity>=1.0.0<2.0.0", { "id": "acme-core", "version": ">=2.0.0<3.0.0" }],
      "endpoints": [
        { "method": "GET", "path": "/demo/hello", "handler": "Acme:Hello" },
        { "method": "POST", "path": "/demo/ping", "handler": "Acme:Ping" }
      ]
    }
    """;

    /// <summary>
    /// 解析清单文本
    /// </summary>
    /// <returns>插件清单</returns>
    [Benchmark(Baseline = true)]
    public FurionPluginManifest ParseManifest() => FurionPluginManifestParser.Parse(ManifestText);
}
