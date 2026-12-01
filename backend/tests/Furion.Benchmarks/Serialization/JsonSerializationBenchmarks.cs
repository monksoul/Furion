// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Serialization;

namespace Furion.Benchmarks.Serialization;

/// <summary>
/// 框架 JSON 序列化与反序列化基准
/// </summary>
/// <remarks>
/// 测平台默认选项下的一次往返。
/// 默认选项含 camelCase、大小写不敏感、枚举字符串与非 ASCII 原样。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class JsonSerializationBenchmarks
{
    /// <summary>
    /// 待序列化的样例记录
    /// </summary>
    private SampleRecord _value = default!;

    /// <summary>
    /// 预序列化的 JSON 文本
    /// </summary>
    private string _json = string.Empty;

    /// <summary>
    /// 构造样例数据并预序列化一份文本
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _value = new SampleRecord(42, "acme-bench-plugin", true, SampleKind.Standard, new DateTimeOffset(2026, 9, 20, 10, 0, 0, TimeSpan.Zero));
        _json = FurionJsonSerializer.Serialize(_value);
    }

    /// <summary>
    /// 序列化一条记录为 JSON 字符串
    /// </summary>
    /// <returns>JSON 字符串</returns>
    [Benchmark(Baseline = true)]
    public string Serialize() => FurionJsonSerializer.Serialize(_value);

    /// <summary>
    /// 反序列化一条记录
    /// </summary>
    /// <returns>记录实例</returns>
    [Benchmark]
    public SampleRecord Deserialize() => FurionJsonSerializer.Deserialize<SampleRecord>(_json)!;

    /// <summary>
    /// 样例记录
    /// </summary>
    /// <param name="Id">标识</param>
    /// <param name="Name">名称</param>
    /// <param name="Enabled">是否启用</param>
    /// <param name="Kind">分类</param>
    /// <param name="ModifiedAt">修改时刻</param>
    public sealed record SampleRecord(int Id, string Name, bool Enabled, SampleKind Kind, DateTimeOffset ModifiedAt);

    /// <summary>
    /// 样例分类，序列化为字符串枚举
    /// </summary>
    public enum SampleKind
    {
        /// <summary>
        /// 标准
        /// </summary>
        Standard,
        /// <summary>
        /// 扩展
        /// </summary>
        Extended
    }
}
