// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Serialization;

/// <summary>
/// 平台统一的 JSON 序列化与反序列化
/// </summary>
/// <remarks>
/// 默认输出 camelCase 属性名，读取时不区分大小写。
/// 枚举写成字符串，时间写成 ISO 8601，中文原样输出。
/// 解析按严格 JSON，注释和尾随逗号都会被拒绝。
/// </remarks>
internal static class FurionJsonSerializer
{
    /// <summary>
    /// 平台默认选项
    /// </summary>
    internal static JsonSerializerOptions PlatformOptions => Volatile.Read(ref s_platformOptions);

    /// <summary>
    /// 平台默认选项的当前实例
    /// </summary>
    private static JsonSerializerOptions s_platformOptions = CreatePlatformOptions();

    /// <summary>
    /// 换一份新的平台默认选项实例
    /// </summary>
    internal static void ResetPlatformOptions() => Volatile.Write(ref s_platformOptions, CreatePlatformOptions());

    /// <summary>
    /// 创建一份平台默认选项
    /// </summary>
    /// <returns>新的平台默认选项</returns>
    private static JsonSerializerOptions CreatePlatformOptions() => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    /// <summary>
    /// 把平台 JSON 约定写入一组选项
    /// </summary>
    /// <param name="options">待统一的选项</param>
    internal static void ApplyPlatformOptions(JsonSerializerOptions options)
    {
        options.PropertyNamingPolicy = PlatformOptions.PropertyNamingPolicy;
        options.PropertyNameCaseInsensitive = true;
        options.Encoder = PlatformOptions.Encoder;
        if (!options.Converters.Any(static converter => converter is JsonStringEnumConverter))
        {
            options.Converters.Add(new JsonStringEnumConverter());
        }
    }

    /// <summary>
    /// 序列化为 JSON 字符串
    /// </summary>
    /// <typeparam name="T">数据类型</typeparam>
    /// <param name="value">数据值</param>
    /// <param name="options">自定义序列化选项，为空时使用平台默认</param>
    /// <returns>JSON 字符串</returns>
    /// <exception cref="FurionSerializationException">值无法序列化时抛出</exception>
    internal static string Serialize<T>(T? value, JsonSerializerOptions? options = null)
    {
        try
        {
            return JsonSerializer.Serialize(value, options ?? PlatformOptions);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new FurionSerializationException("The value of type " + typeof(T).FullName + " cannot be serialized.",
                ex);
        }
    }

    /// <summary>
    /// 序列化为 UTF-8 字节
    /// </summary>
    /// <typeparam name="T">数据类型</typeparam>
    /// <param name="value">数据值</param>
    /// <param name="options">自定义序列化选项，为空时使用平台默认</param>
    /// <returns>UTF-8 字节</returns>
    /// <exception cref="FurionSerializationException">值无法序列化时抛出</exception>
    internal static byte[] SerializeToUtf8Bytes<T>(T? value, JsonSerializerOptions? options = null)
    {
        try
        {
            return JsonSerializer.SerializeToUtf8Bytes(value, options ?? PlatformOptions);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new FurionSerializationException("The value of type " + typeof(T).FullName + " cannot be serialized.",
                ex);
        }
    }

    /// <summary>
    /// 反序列化 JSON 字符串
    /// </summary>
    /// <typeparam name="T">数据类型</typeparam>
    /// <param name="json">JSON 文本</param>
    /// <param name="options">自定义序列化选项，为空时使用平台默认</param>
    /// <returns>数据值</returns>
    /// <exception cref="ArgumentNullException">JSON 文本为空时抛出</exception>
    /// <exception cref="FurionSerializationException">JSON 非法或类型不匹配时抛出</exception>
    internal static T? Deserialize<T>(string json, JsonSerializerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        var value = Deserialize(json, typeof(T), options);
        if (value is null)
        {
            return default(T) is not null
                ? throw new FurionSerializationException("The JSON payload 'null' cannot be converted to " +
                                                         typeof(T).FullName + ".")
                : default;
        }

        return (T)value;
    }

    /// <summary>
    /// 按类型反序列化 JSON 字符串
    /// </summary>
    /// <param name="json">JSON 文本</param>
    /// <param name="type">目标类型</param>
    /// <param name="options">自定义序列化选项，为空时使用平台默认</param>
    /// <returns>数据值</returns>
    /// <exception cref="ArgumentNullException">JSON 文本或类型为空时抛出</exception>
    /// <exception cref="FurionSerializationException">JSON 非法或类型不匹配时抛出</exception>
    internal static object? Deserialize(string json, Type type, JsonSerializerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(type);
        try
        {
            return JsonSerializer.Deserialize(json, type, options ?? PlatformOptions);
        }
        catch (JsonException ex)
        {
            throw new FurionSerializationException("The JSON is invalid or does not match type " + type.FullName + ".",
                ex);
        }
        catch (NotSupportedException ex)
        {
            throw new FurionSerializationException("The type " + type.FullName + " cannot be deserialized.", ex);
        }
    }

    /// <summary>
    /// 序列化到流
    /// </summary>
    /// <typeparam name="T">数据类型</typeparam>
    /// <param name="stream">目标流</param>
    /// <param name="value">数据值</param>
    /// <param name="options">自定义序列化选项，为空时使用平台默认</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">目标流为空时抛出</exception>
    /// <exception cref="FurionSerializationException">值无法序列化时抛出</exception>
    internal static async Task SerializeAsync<T>(Stream stream, T? value, JsonSerializerOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        try
        {
            await JsonSerializer.SerializeAsync(stream, value, options ?? PlatformOptions, cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new FurionSerializationException("The value of type " + typeof(T).FullName + " cannot be serialized.",
                ex);
        }
    }

    /// <summary>
    /// 从流反序列化
    /// </summary>
    /// <typeparam name="T">数据类型</typeparam>
    /// <param name="stream">源流</param>
    /// <param name="options">自定义序列化选项，为空时使用平台默认</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>数据值</returns>
    /// <exception cref="ArgumentNullException">源流为空时抛出</exception>
    /// <exception cref="FurionSerializationException">JSON 非法、类型不匹配或类型无法反序列化时抛出</exception>
    internal static async Task<T?> DeserializeAsync<T>(Stream stream, JsonSerializerOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        try
        {
            return await JsonSerializer.DeserializeAsync<T>(stream, options ?? PlatformOptions, cancellationToken);
        }
        catch (JsonException ex)
        {
            throw new FurionSerializationException(
                "The JSON is invalid or does not match type " + typeof(T).FullName + ".", ex);
        }
        catch (NotSupportedException ex)
        {
            throw new FurionSerializationException("The type " + typeof(T).FullName + " cannot be deserialized.", ex);
        }
    }
}
