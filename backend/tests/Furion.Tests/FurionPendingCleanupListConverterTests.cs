// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 待清理清单 JSON 转换器的双形状兼容测试
/// </summary>
/// <remarks>
/// 旧台账里元素是插件标识字符串，新台账写出对象。
/// 读取两种形状都要成功，其他形状必须明确失败而不是静默跳过。
/// </remarks>
public sealed class FurionPendingCleanupListConverterTests
{
    /// <summary>
    /// 转换器选项
    /// </summary>
    private static readonly JsonSerializerOptions s_options = new()
    {
        Converters = { new FurionPendingCleanupListConverter() }
    };

    /// <summary>
    /// 验证字符串与对象两种元素都能读出
    /// </summary>
    [Test]
    public async Task Read_AcceptsStringAndObjectShapes()
    {
        const string json = """
            [
              "legacy-plugin",
              { "pluginId": "new-plugin", "removeData": true, "attempts": 3, "abandoned": true },
              { "PluginId": "pascal-plugin" }
            ]
            """;

        var entries = JsonSerializer.Deserialize<List<FurionPendingCleanupEntry>>(json, s_options);

        await Assert.That(entries).IsNotNull();
        await Assert.That(entries).Count().IsEqualTo(3);
        await Assert.That(entries[0].PluginId).IsEqualTo("legacy-plugin");
        await Assert.That(entries[0].RemoveData).IsFalse();
        await Assert.That(entries[1].PluginId).IsEqualTo("new-plugin");
        await Assert.That(entries[1].RemoveData).IsTrue();
        await Assert.That(entries[1].Attempts).IsEqualTo(3);
        await Assert.That(entries[1].Abandoned).IsTrue();
        await Assert.That(entries[2].PluginId).IsEqualTo("pascal-plugin");
    }

    /// <summary>
    /// 验证登记时刻在读写往返中保留
    /// </summary>
    /// <remarks>
    /// 清扫依赖登记时刻判断重装，转换器丢字段会把重装误判成待清理。
    /// </remarks>
    [Test]
    public async Task RoundTrip_PreservesRecordedAt()
    {
        var recordedAt = new DateTimeOffset(2026, 11, 21, 8, 30, 0, TimeSpan.Zero);
        List<FurionPendingCleanupEntry> entries = [new() { PluginId = "demo", RemoveRecord = true, RecordedAt = recordedAt }];

        var json = JsonSerializer.Serialize(entries, s_options);
        var restored = JsonSerializer.Deserialize<List<FurionPendingCleanupEntry>>(json, s_options);

        await Assert.That(restored).IsNotNull();
        await Assert.That(restored![0].RecordedAt).IsEqualTo(recordedAt);
    }

    /// <summary>
    /// 验证非字符串非对象的元素被拒绝
    /// </summary>
    [Test]
    public async Task Read_RejectsNumericElement()
    {
        const string json = """[ 42 ]""";

        await Assert.That(() => JsonSerializer.Deserialize<List<FurionPendingCleanupEntry>>(json, s_options)).ThrowsExactly<JsonException>();
    }
}
