// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// JSON 序列化器的测试
/// </summary>
/// <remarks>
/// 默认输出 camelCase，读入不区分大小写，枚举写成字符串。
/// 非 ASCII 字符原样输出，HTML 敏感字符照旧转义。
/// 读写失败都包成 FurionSerializationException，错误码是 serialization.operation_failed。
/// </remarks>
public sealed class FurionJsonSerializerTests
{
    /// <summary>
    /// 验证往返序列化与 camelCase 输出
    /// </summary>
    [Test]
    public async Task SerializeDeserialize_RoundTrip_WithCamelCase()
    {
        var json = FurionJsonSerializer.Serialize(new DemoModel { DisplayName = "x", Order = 3 });

        await Assert.That(json).Contains("displayName");
        await Assert.That(json).DoesNotContain("DisplayName");
        var value = FurionJsonSerializer.Deserialize<DemoModel>(json);
        await Assert.That(value!.DisplayName).IsEqualTo("x");
        await Assert.That(value.Order).IsEqualTo(3);
    }

    /// <summary>
    /// 验证枚举字符串与大小写不敏感读取
    /// </summary>
    [Test]
    public async Task EnumAsString_And_CaseInsensitiveRead()
    {
        var json = FurionJsonSerializer.Serialize(new EnumModel { Level = DemoLevel.High });
        await Assert.That(json).Contains("\"High\"");
        var value = FurionJsonSerializer.Deserialize<EnumModel>("{\"level\":\"high\"}");
        await Assert.That(value!.Level).IsEqualTo(DemoLevel.High);
    }

    /// <summary>
    /// 验证非 ASCII 原样输出且 HTML 敏感字符仍转义
    /// </summary>
    [Test]
    public async Task NonAscii_StaysRaw_AndHtmlSensitiveStillEscaped()
    {
        var json = FurionJsonSerializer.Serialize(new DemoModel { DisplayName = "中文演示" });

        await Assert.That(json).Contains("中文演示");
        await Assert.That(json).DoesNotContain("\\u");
        var escaped = FurionJsonSerializer.Serialize(new DemoModel { DisplayName = "<script>" });
        await Assert.That(escaped).Contains("\\u003C");
    }

    /// <summary>
    /// 验证按类型反序列化
    /// </summary>
    [Test]
    public async Task Deserialize_ByType_ReturnsInstance()
    {
        var value = FurionJsonSerializer.Deserialize("{\"displayName\":\"by-type\"}", typeof(DemoModel));

        await Assert.That(value).IsTypeOf<DemoModel>();
        await Assert.That(((DemoModel)value!).DisplayName).IsEqualTo("by-type");
    }

    /// <summary>
    /// 验证非法 JSON 与类型不匹配包装异常
    /// </summary>
    [Test]
    public async Task Deserialize_InvalidOrMismatched_ThrowsFurionSerializationException()
    {
        var invalid = (await Assert.That(() => FurionJsonSerializer.Deserialize<DemoModel>("not-json")).ThrowsExactly<FurionSerializationException>())!;
        var mismatched = (await Assert.That(() => FurionJsonSerializer.Deserialize<DemoModel>("{\"order\":\"abc\"}")).ThrowsExactly<FurionSerializationException>())!;

        await Assert.That(invalid.Code).IsEqualTo("serialization.operation_failed");
        await Assert.That(mismatched.Code).IsEqualTo("serialization.operation_failed");
    }

    /// <summary>
    /// 验证空参数校验
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task NullArguments_Throw(CancellationToken cancellationToken)
    {
        var exception = (await Assert.That(() => FurionJsonSerializer.Deserialize<DemoModel>(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("json");
        var exception2 = (await Assert.That(() => FurionJsonSerializer.Deserialize(null!, typeof(DemoModel))).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("json");
        var exception3 = (await Assert.That(() => FurionJsonSerializer.Deserialize("{}", null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("type");
        var exception4 = (await Assert.That(() => FurionJsonSerializer.SerializeAsync<DemoModel>(null!, new DemoModel(), cancellationToken: cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception4.ParamName).IsEqualTo("stream");
        var exception5 = (await Assert.That(() => FurionJsonSerializer.DeserializeAsync<DemoModel>(null!, cancellationToken: cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception5.ParamName).IsEqualTo("stream");
    }

    /// <summary>
    /// 验证流序列化往返
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Stream_SerializeDeserialize_RoundTrip(CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream();
        await FurionJsonSerializer.SerializeAsync(stream, new DemoModel { DisplayName = "stream", Order = 7 }, cancellationToken: cancellationToken);
        stream.Position = 0;
        var value = await FurionJsonSerializer.DeserializeAsync<DemoModel>(stream, cancellationToken: cancellationToken);

        await Assert.That(value!.DisplayName).IsEqualTo("stream");
    }

    /// <summary>
    /// 验证流非法 JSON 包装异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Stream_InvalidJson_ThrowsFurionSerializationException(CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("bad"));
        var exception = (await Assert.That(() => FurionJsonSerializer.DeserializeAsync<DemoModel>(stream, cancellationToken: cancellationToken)).ThrowsExactly<FurionSerializationException>())!;

        await Assert.That(exception.Code).IsEqualTo("serialization.operation_failed");
    }

    /// <summary>
    /// 验证流反序列化不支持类型时包装异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Stream_UnsupportedType_ThrowsFurionSerializationException(CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("{}"));
        var exception = (await Assert.That(() => FurionJsonSerializer.DeserializeAsync<Type>(stream, cancellationToken: cancellationToken)).ThrowsExactly<FurionSerializationException>())!;

        await Assert.That(exception.Code).IsEqualTo("serialization.operation_failed");
    }

    /// <summary>
    /// 验证 UTF-8 字节序列化与不受支持类型包装
    /// </summary>
    [Test]
    public async Task SerializeToUtf8Bytes_SerializesAndWrapsUnsupported()
    {
        var bytes = FurionJsonSerializer.SerializeToUtf8Bytes(new DemoModel { DisplayName = "demo" });
        await Assert.That(Encoding.UTF8.GetString(bytes)).IsEqualTo("{\"displayName\":\"demo\",\"order\":0}");

        var exception = (await Assert.That(() => FurionJsonSerializer.SerializeToUtf8Bytes(typeof(DemoModel))).ThrowsExactly<FurionSerializationException>())!;
        await Assert.That(exception.Code).IsEqualTo("serialization.operation_failed");
        await Assert.That(exception.InnerException).IsTypeOf<NotSupportedException>();
    }

    /// <summary>
    /// 验证不受支持类型序列化包装异常
    /// </summary>
    [Test]
    public async Task Serialize_UnsupportedType_ThrowsFurionSerializationException()
    {
        var exception = (await Assert.That(() => FurionJsonSerializer.Serialize(typeof(DemoModel))).ThrowsExactly<FurionSerializationException>())!;

        await Assert.That(exception.Code).IsEqualTo("serialization.operation_failed");
        await Assert.That(exception.InnerException).IsTypeOf<NotSupportedException>();
    }

    /// <summary>
    /// 验证不受支持类型反序列化包装异常
    /// </summary>
    [Test]
    public async Task Deserialize_UnsupportedType_ThrowsFurionSerializationException()
    {
        var exception = (await Assert.That(() => FurionJsonSerializer.Deserialize("{}", typeof(Type))).ThrowsExactly<FurionSerializationException>())!;

        await Assert.That(exception.Code).IsEqualTo("serialization.operation_failed");
        await Assert.That(exception.InnerException).IsTypeOf<NotSupportedException>();
    }

    /// <summary>
    /// 验证流上不受支持类型序列化包装异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SerializeAsync_UnsupportedType_ThrowsFurionSerializationException(CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream();
        var exception = (await Assert.That(() => FurionJsonSerializer.SerializeAsync(stream, typeof(DemoModel), cancellationToken: cancellationToken)).ThrowsExactly<FurionSerializationException>())!;

        await Assert.That(exception.Code).IsEqualTo("serialization.operation_failed");
        await Assert.That(exception.InnerException).IsTypeOf<NotSupportedException>();
    }

    /// <summary>
    /// 验证自定义选项覆盖命名策略输出 PascalCase
    /// </summary>
    [Test]
    public async Task Serialize_CustomOptions_PascalCaseOutput()
    {
        var json = FurionJsonSerializer.Serialize(new DemoModel { DisplayName = "x", Order = 1 }, new JsonSerializerOptions { PropertyNamingPolicy = null });

        await Assert.That(json).Contains("DisplayName");
        await Assert.That(json).DoesNotContain("displayName");
    }

    /// <summary>
    /// 验证自定义选项大小写敏感读取
    /// </summary>
    [Test]
    public async Task Deserialize_CustomOptions_CaseSensitiveRead()
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = false };

        await Assert.That(FurionJsonSerializer.Deserialize<DemoModel>("{\"DisplayName\":\"x\"}", options)!.DisplayName).IsEqualTo("x");
        await Assert.That(FurionJsonSerializer.Deserialize<DemoModel>("{\"displayName\":\"x\"}", options)!.DisplayName).IsNull();
    }

    /// <summary>
    /// 验证按类型与流重载同样接受自定义选项
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deserialize_Overloads_CustomOptionsApply(CancellationToken cancellationToken)
    {
        var options = new JsonSerializerOptions { PropertyNamingPolicy = null };

        var byType = FurionJsonSerializer.Deserialize("{\"DisplayName\":\"t\"}", typeof(DemoModel), options);
        await Assert.That(((DemoModel)byType!).DisplayName).IsEqualTo("t");

        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("{\"DisplayName\":\"s\"}"));
        var fromStream = await FurionJsonSerializer.DeserializeAsync<DemoModel>(stream, options, cancellationToken);
        await Assert.That(fromStream!.DisplayName).IsEqualTo("s");
    }

    /// <summary>
    /// 验证流序列化接受自定义选项缩进输出
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SerializeAsync_CustomOptions_WritesIndented(CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream();
        await FurionJsonSerializer.SerializeAsync(stream, new DemoModel { DisplayName = "x" }, new JsonSerializerOptions { PropertyNamingPolicy = null, WriteIndented = true }, cancellationToken);
        var json = Encoding.UTF8.GetString(stream.ToArray());

        await Assert.That(json).Contains(Environment.NewLine);
        await Assert.That(json).Contains("DisplayName");
    }

    /// <summary>
    /// 测试用序列化演示模型
    /// </summary>
    /// <remarks>
    /// 含展示名与顺序两个属性。
    /// 往返序列化、命名策略与异常包装断言都拿它当样本。
    /// </remarks>
    private sealed class DemoModel
    {
        /// <summary>
        /// 展示名
        /// </summary>
        public string? DisplayName { get; init; }

        /// <summary>
        /// 顺序
        /// </summary>
        public int Order { get; init; }
    }

    /// <summary>
    /// 测试用枚举包装模型
    /// </summary>
    /// <remarks>
    /// 只含一个级别属性。
    /// 验证枚举按字符串写出与不区分大小写读入。
    /// </remarks>
    private sealed class EnumModel
    {
        /// <summary>
        /// 级别
        /// </summary>
        public DemoLevel Level { get; init; }
    }

    /// <summary>
    /// 测试用级别枚举
    /// </summary>
    /// <remarks>
    /// 只有低与高两个取值，配合枚举模型验证枚举字符串读写。
    /// </remarks>
    private enum DemoLevel
    {
        /// <summary>
        /// 低
        /// </summary>
        Low,

        /// <summary>
        /// 高
        /// </summary>
        High
    }

    /// <summary>
    /// 值类型目标反序列化 null 时抛平台序列化异常
    /// </summary>
    [Test]
    public async Task Deserialize_NullPayloadForValueType_Throws()
    {
        var exception = (await Assert.That(() => FurionJsonSerializer.Deserialize<int>("null")).ThrowsExactly<FurionSerializationException>())!;

        await Assert.That(exception.Code).IsEqualTo("serialization.operation_failed");
    }

    /// <summary>
    /// 引用类型目标反序列化 null 时返回空
    /// </summary>
    [Test]
    public async Task Deserialize_NullPayloadForReferenceType_ReturnsNull()
        => await Assert.That(FurionJsonSerializer.Deserialize<DemoModel>("null")).IsNull();

    /// <summary>
    /// 验证对象图有环时序列化包装平台异常
    /// </summary>
    [Test]
    public async Task Serialize_CyclicGraph_ThrowsFurionSerializationExceptionWithJsonException()
    {
        var model = new CyclicModel();
        model.Self = model;

        var exception = (await Assert.That(() => FurionJsonSerializer.Serialize(model)).ThrowsExactly<FurionSerializationException>())!;

        await Assert.That(exception.Code).IsEqualTo("serialization.operation_failed");
        await Assert.That(exception.InnerException).IsTypeOf<JsonException>();
    }

    /// <summary>
    /// 自引用模型
    /// </summary>
    private sealed class CyclicModel
    {
        /// <summary>
        /// 指向自身的引用
        /// </summary>
        public CyclicModel? Self { get; set; }
    }
}
