// ------------------------------------------------------------------------
// 版权信息
// 版权归百小僧及百签科技（广东）有限公司所有。
// 所有权利保留。
// 官方网站：https://baiqian.com
//
// 许可证信息
// Furion 项目主要遵循 MIT 许可证和 Apache 许可证（版本 2.0）进行分发和使用。
// 许可证的完整文本可以在源代码树根目录中的 LICENSE-APACHE 和 LICENSE-MIT 文件中找到。
// 官方网站：https://furion.net
//
// 使用条款
// 使用本代码应遵守相关法律法规和许可证的要求。
//
// 免责声明
// 对于因使用本代码而产生的任何直接、间接、偶然、特殊或后果性损害，我们不承担任何责任。
//
// 其他重要信息
// Furion 项目的版权、商标、专利和其他相关权利均受相应法律法规的保护。
// 有关 Furion 项目的其他详细信息，请参阅位于源代码树根目录中的 COPYRIGHT 和 DISCLAIMER 文件。
//
// 更多信息
// 请访问 https://gitee.com/dotnetchina/Furion 获取更多关于 Furion 项目的许可证和版权信息。
// ------------------------------------------------------------------------

using Furion.Extensions;
using Furion.HttpRemote.Extensions;
using Furion.Utilities;
using Microsoft.Net.Http.Headers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ContentDispositionHeaderValue = System.Net.Http.Headers.ContentDispositionHeaderValue;

namespace Furion.HttpRemote;

/// <summary>
///     HTTP 远程请求模块帮助类
/// </summary>
internal static partial class Helpers
{
    /// <summary>
    ///     共享 <see cref="HttpClient" /> 实例
    /// </summary>
    /// <remarks>参考文献：https://learn.microsoft.com/zh-cn/dotnet/fundamentals/networking/http/httpclient-guidelines#recommended-use。</remarks>
    internal static readonly Lazy<HttpClient> SharedClient = new(() =>
    {
        // 初始化 HttpClient 实例
        var httpClient = new HttpClient(new SocketsHttpHandler
        {
            // 2 分钟轮换一次连接
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(1),
            // 防止突发流量击穿下游
            MaxConnectionsPerServer = 100
        });

        // 限制响应内容最大缓存字节数（100MB）
        httpClient.MaxResponseContentBufferSize = 104857600L;

        // 为 HttpClient 启用标准请求标头
        httpClient.UseStandardRequestHeaders();

        // 设置默认 User-Agent
        httpClient.DefaultRequestHeaders.TryAddWithoutValidation(HeaderNames.UserAgent, UserAgents.Edge.PC);

        return httpClient;
    });

    /// <summary>
    ///     HTTP QUERY <see cref="HttpMethod" /> 静态实例
    /// </summary>
    internal static readonly HttpMethod HttpQuery = new("QUERY");

    /// <summary>
    ///     根据 Content-Encoding 自动包装解压流
    /// </summary>
    /// <remarks>支持 gzip/deflate/br/zstd 解压。</remarks>
    /// <param name="rawStream">
    ///     <see cref="Stream" />
    /// </param>
    /// <param name="httpResponseMessage">
    ///     <see cref="HttpResponseMessage" />
    /// </param>
    /// <returns>
    ///     <see cref="Stream" />
    /// </returns>
    internal static Stream WrapDecompressionStream(Stream rawStream, HttpResponseMessage httpResponseMessage) =>
        WrapDecompressionStream(rawStream,
            httpResponseMessage.Content.Headers.ContentEncoding.FirstOrDefault()?.Trim().ToLowerInvariant());

    /// <summary>
    ///     根据 Content-Encoding 自动包装解压流
    /// </summary>
    /// <remarks>支持 gzip/deflate/br/zstd 解压。</remarks>
    /// <param name="rawStream">
    ///     <see cref="Stream" />
    /// </param>
    /// <param name="contentEncoding">内容编码</param>
    /// <returns>
    ///     <see cref="Stream" />
    /// </returns>
    internal static Stream WrapDecompressionStream(Stream rawStream, string? contentEncoding)
    {
        // 检查是否是 WebAssembly 应用
        if (OperatingSystem.IsBrowser())
        {
            return rawStream;
        }

        // 检查释放已是解压流
        if (rawStream is GZipStream or DeflateStream or BrotliStream
#if NET11_0_OR_GREATER
            or ZstandardStream
#endif
           )
        {
            return rawStream;
        }

        // 尝试解压操作
        return contentEncoding switch
        {
            "gzip" => new GZipStream(rawStream, CompressionMode.Decompress, true),
            "deflate" => new DeflateStream(rawStream, CompressionMode.Decompress, true),
            "br" => new BrotliStream(rawStream, CompressionMode.Decompress, true),
#if NET11_0_OR_GREATER
            "zstd" => new ZstandardStream(rawStream, CompressionMode.Decompress, true),
#endif
            _ => rawStream
        };
    }

    /// <summary>
    ///     尝试将字符串按第一个冒号拆分为键值对
    /// </summary>
    /// <remarks>如果输入非空且至少包含一个冒号，返回 <c>true</c>，否则返回 <c>false</c>。</remarks>
    /// <param name="input">待拆分的字符串</param>
    /// <param name="key">输出拆分后的键</param>
    /// <param name="value">输出拆分后的值</param>
    /// <returns>
    ///     <see cref="bool" />
    /// </returns>
    internal static bool TrySplitHeader(string input, [NotNullWhen(true)] out string? key, out string? value)
    {
        key = null;
        value = null;

        // 空检查
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        // 检查是否包含冒号
        var colonIndex = input.IndexOf(':');
        if (colonIndex < 0)
        {
            return false;
        }

        // 冒号前为 key，冒号后为 value
        key = input[..colonIndex].Trim();
        value = input[(colonIndex + 1)..].Trim();

        return true;
    }

    /// <summary>
    ///     从互联网 URL 地址中加载流
    /// </summary>
    /// <param name="requestUri">互联网 URL 地址</param>
    /// <param name="configure">自定义配置委托</param>
    /// <param name="httpMethod"><see cref="HttpMethod" />，默认值为：<see cref="HttpMethod.Get" /></param>
    /// <returns>
    ///     <see cref="Stream" />
    /// </returns>
    /// <exception cref="ArgumentException"></exception>
    /// <exception cref="InvalidOperationException"></exception>
    internal static Stream GetStreamFromRemote(string requestUri, Action<HttpRequestMessage>? configure = null,
        HttpMethod? httpMethod = null)
    {
        // 空检查
        ArgumentException.ThrowIfNullOrWhiteSpace(requestUri);

        // 检查 URL 地址是否是互联网地址
        if (!NetworkUtility.IsWebUrl(requestUri))
        {
            throw new ArgumentException($"Invalid internet address: `{requestUri}`.", nameof(requestUri));
        }

        try
        {
            // 初始化 HttpRequestMessage 实例
            var httpRequestMessage = new HttpRequestMessage(httpMethod ?? HttpMethod.Get, requestUri);

            // 调用自定义配置委托
            configure?.Invoke(httpRequestMessage);

            // 发送 HTTP 远程请求
            var httpResponseMessage =
                SharedClient.Value.Send(httpRequestMessage, HttpCompletionOption.ResponseHeadersRead);

            // 确保请求成功
            httpResponseMessage.EnsureSuccessStatusCode();

            // 读取流并返回
            return httpResponseMessage.Content.ReadAsStream();
        }
        catch (Exception e)
        {
            throw new InvalidOperationException($"Failed to load stream from internet address: `{requestUri}`.", e);
        }
    }

    /// <summary>
    ///     从 <see cref="Uri" /> 中解析文件的名称
    /// </summary>
    /// <param name="uri">
    ///     <see cref="Uri" />
    /// </param>
    /// <returns>
    ///     <see cref="string" />
    /// </returns>
    internal static string? GetFileNameFromUri(Uri? uri)
    {
        // 空检查
        if (uri is null)
        {
            return null;
        }

        // 获取 URL 的绝对路径
        var path = uri.AbsolutePath;

        // 使用 / 分割路径，并获取最后一个部分作为潜在的文件的名称
        var parts = path.Split('/');
        var fileName = parts.Length > 0 ? parts[^1] : string.Empty;

        // 检查文件的名称是否为空或仅由点组成
        if (string.IsNullOrEmpty(fileName) || fileName.Trim('.').Length == 0)
        {
            return string.Empty;
        }

        // 查找文件的名称中的查询字符串开始位置。如果存在查询字符串，则去除它
        var queryStartIndex = fileName.IndexOf('?');
        if (queryStartIndex != -1)
        {
            fileName = fileName[..queryStartIndex];
        }

        // 检查文件的名称是否包含有效的扩展名
        var lastDotIndex = fileName.LastIndexOf('.');
        if (lastDotIndex == -1 || lastDotIndex == fileName.Length - 1)
        {
            return string.Empty;
        }

        // 将字符串转换为其未转义表示形式
        return Uri.UnescapeDataString(fileName).Trim('"');
    }

    /// <summary>
    ///     解析 HTTP 谓词
    /// </summary>
    /// <param name="httpMethod">HTTP 谓词</param>
    /// <returns>
    ///     <see cref="HttpMethod" />
    /// </returns>
    internal static HttpMethod ParseHttpMethod(string? httpMethod)
    {
        // 空检查
        ArgumentException.ThrowIfNullOrWhiteSpace(httpMethod);

        return HttpMethod.Parse(httpMethod);
    }

    /// <summary>
    ///     检查 HTTP 状态码是否是重定向状态码并返回重定向时应使用的 HTTP 请求方法
    /// </summary>
    /// <param name="statusCode">
    ///     <see cref="HttpStatusCode" />
    /// </param>
    /// <param name="originalHttpMethod">
    ///     <see cref="HttpMethod" />
    /// </param>
    /// <param name="httpMethod">
    ///     <see cref="HttpMethod" />
    /// </param>
    /// <returns>
    ///     <see cref="bool" />
    /// </returns>
    internal static bool DetermineRedirectMethod(HttpStatusCode statusCode, HttpMethod originalHttpMethod,
        [NotNullWhen(true)] out HttpMethod? httpMethod)
    {
        switch (statusCode)
        {
            // 300, 301, 302, 303 使用 GET 请求
            case HttpStatusCode.Ambiguous or HttpStatusCode.Moved or HttpStatusCode.Redirect
                or HttpStatusCode.RedirectMethod:
                // Query 同样使用 Get 重定向，参考文献：https://www.rfc-editor.org/info/rfc10008/#appendix-A.5-3
                httpMethod = HttpMethod.Get;
                return true;
            // 307, 308 保持原来请求
            case HttpStatusCode.RedirectKeepVerb:
            case var code when (int)code == 308:
                httpMethod = originalHttpMethod;
                return true;
            default:
                httpMethod = null;
                return false;
        }
    }

    /// <summary>
    ///     从给定的绝对 URI 中解析出基础地址
    /// </summary>
    /// <param name="requestUri">请求地址</param>
    /// <returns>
    ///     <see cref="Uri" />
    /// </returns>
    /// <exception cref="ArgumentException"></exception>
    internal static Uri ParseBaseAddress(Uri? requestUri)
    {
        // 空检查
        ArgumentNullException.ThrowIfNull(requestUri);

        // 检查是否是绝对地址
        if (!requestUri.IsAbsoluteUri)
        {
            throw new ArgumentException("The requestUri must be an absolute URI.", nameof(requestUri));
        }

        return new Uri(
            $"{requestUri.Scheme}://{requestUri.Host}{(requestUri.IsDefaultPort ? string.Empty : $":{requestUri.Port}")}");
    }

    /// <summary>
    ///     根据原始内容推断内容类型，失败时返回默认值
    /// </summary>
    /// <param name="rawContent">原始请求内容</param>
    /// <param name="defaultContentType">默认请求内容类型</param>
    /// <returns>
    ///     <see cref="string" />
    /// </returns>
    internal static string GetContentTypeOrDefault(object? rawContent, string? defaultContentType)
    {
        switch (rawContent)
        {
            // 检查是否是 HttpContent 类型
            case HttpContent httpContent:
                {
                    // 获取 Content-Type 标头
                    var contentType = httpContent.Headers.ContentType?.MediaType;

                    // 空检查
                    if (!string.IsNullOrWhiteSpace(contentType))
                    {
                        return contentType;
                    }

                    break;
                }
            // 检查是否是 JsonNode 类型
            case JsonNode jsonNode:
                {
                    return jsonNode.GetValueKind() is JsonValueKind.Object or JsonValueKind.Array
                        ? MediaTypeNames.Application.Json
                        : MediaTypeNames.Text.Plain;
                }
            // 检查是否是 JsonElement 类型
            case JsonElement jsonElement:
                {
                    return jsonElement.ValueKind is JsonValueKind.Object or JsonValueKind.Array
                        ? MediaTypeNames.Application.Json
                        : MediaTypeNames.Text.Plain;
                }
        }

        return rawContent switch
        {
            JsonContent => MediaTypeNames.Application.Json,
            FormUrlEncodedContent => MediaTypeNames.Application.FormUrlEncoded,
            StringContent => MediaTypeNames.Text.Plain,
            ByteArrayContent or StreamContent or ReadOnlyMemoryContent => MediaTypeNames.Application.Octet,
            byte[] or Stream or ReadOnlyMemory<byte> => MediaTypeNames.Application.Octet,
            MultipartFormDataContent => MediaTypeNames.Multipart.FormData,
            MultipartContent => "multipart/mixed",
            // ReSharper disable once DuplicatedSwitchExpressionArms
            HttpContent => MediaTypeNames.Application.Octet,
            MultipartFile => MediaTypeNames.Application.Octet,
            FileInfo fileInfo => FileTypeMapper.GetContentType(fileInfo.Name),
            not null when !rawContent.GetType().IsBaseTypeOrEnumOrCollection() => MediaTypeNames.Application.Json,
            _ => defaultContentType ?? MediaTypeNames.Text.Plain
        };
    }

    /// <summary>
    ///     尝试从响应标头 <c>Content-Disposition</c> 中解析文件名
    /// </summary>
    /// <param name="contentDisposition">
    ///     <see cref="ContentDispositionHeaderValue" />
    /// </param>
    /// <returns>
    ///     <see cref="string" />
    /// </returns>
    internal static string? ExtractFileNameFromContentDisposition(ContentDispositionHeaderValue? contentDisposition)
    {
        // 空检查
        if (contentDisposition is null)
        {
            return null;
        }

        // 优先检查并使用 filename*
        if (!string.IsNullOrWhiteSpace(contentDisposition.FileNameStar))
        {
            return contentDisposition.FileNameStar;
        }

        // 回退检查并使用原始 "filename=" 参数值
        var rawFileName = contentDisposition.Parameters
            .FirstOrDefault(u => string.Equals(u.Name, "filename", StringComparison.OrdinalIgnoreCase))?.Value;

        // 空检查
        if (string.IsNullOrWhiteSpace(rawFileName))
        {
            // 如果 Parameters 中没有，尝试使用 FileName 属性
            return string.IsNullOrWhiteSpace(contentDisposition.FileName) ? null : contentDisposition.FileName;
        }

        // 去除首尾可能存在的空白和双引号
        var fileName = rawFileName.Trim();
        if (fileName.StartsWith('"') && fileName.EndsWith('"') && fileName.Length >= 2)
        {
            fileName = fileName[1..^1];
        }

        // 尝试解码 RFC 2047、RFC 5987 或修复 Mojibake
        return DecodeEncodedWord(fileName);
    }

    /// <summary>
    ///     将传入的字符串数组中所有非空白字符串用换行符（\r\n）拼接成一个字符串
    /// </summary>
    /// <param name="lines">字符串数组</param>
    /// <returns>
    ///     <see cref="string" />
    /// </returns>
    internal static string JoinNonEmptyLines(params string?[]? lines) =>
        lines is null or { Length: 0 }
            ? string.Empty
            : string.Join("\r\n", lines.Where(line => !string.IsNullOrWhiteSpace(line)));

    /// <summary>
    ///     组合基地址和请求地址
    /// </summary>
    /// <param name="baseUrl">基地址</param>
    /// <param name="requestUrl">请求地址</param>
    /// <returns>
    ///     <see cref="string" />
    /// </returns>
    internal static string CombineUrl(string? baseUrl, string? requestUrl)
    {
        // 空检查
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            return requestUrl ?? string.Empty;
        }

        // 空检查
        if (string.IsNullOrWhiteSpace(requestUrl))
        {
            return baseUrl;
        }

        // 检查请求地址是否是绝对地址
        if (Uri.TryCreate(requestUrl, UriKind.Absolute, out _))
        {
            return requestUrl;
        }

        // 检查基地址是否是绝对地址
        // ReSharper disable once InvertIf
        if (Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri))
        {
            var fullUri = new Uri(baseUri, requestUrl);
            return fullUri.OriginalString;
        }

        return baseUrl.TrimEnd('/') + "/" + requestUrl.TrimStart('/');
    }

    /// <summary>
    ///     解码 HTTP Header 中的编码字
    /// </summary>
    /// <remarks>
    ///     自动识别并解码 RFC 2047（=?charset?encoding?text?=）、RFC 5987（charset'language'value）以及 UTF-8 字节被误读为 Latin-1
    ///     的编码错乱（Mojibake）情况。
    /// </remarks>
    /// <param name="input">待解码的字符串</param>
    /// <returns>
    ///     <see cref="string" />
    /// </returns>
    internal static string DecodeEncodedWord(string? input)
    {
        // 空检查
        if (string.IsNullOrWhiteSpace(input))
        {
            return string.Empty;
        }

        // 尝试解码 RFC 2047
        if (RFC2047Regex().IsMatch(input))
        {
            // RFC 2047 规定：相邻编码字之间的空白应被忽略
            var collapsed = EncodedWordGapRegex().Replace(input, "?==?");

            return RFC2047Regex().Replace(collapsed, match =>
            {
                var charset = match.Groups["charset"].Value;
                var encoding = match.Groups["encoding"].Value.ToUpperInvariant();
                var encodedText = match.Groups["text"].Value;

                try
                {
                    var bytes = encoding == "B"
                        ? Convert.FromBase64String(encodedText)
                        : DecodeEncodedBytes(encodedText, '=');

                    return GetEncodingSafe(charset).GetString(bytes);
                }
                catch
                {
                    return match.Value;
                }
            });
        }

        // 尝试解码 RFC 5987
        var firstQuote = input.IndexOf('\'');
        if (firstQuote > 0)
        {
            var secondQuote = input.IndexOf('\'', firstQuote + 1);
            if (secondQuote > firstQuote)
            {
                var charset = input[..firstQuote];
                var encodedValue = input[(secondQuote + 1)..];

                try
                {
                    var bytes = DecodeEncodedBytes(encodedValue, '%');
                    return GetEncodingSafe(charset).GetString(bytes);
                }
                catch
                {
                    return input;
                }
            }
        }

        // 尝试修复 UTF-8 字节被误读为 Latin-1 的编码错乱（Mojibake）
        // ReSharper disable once InvertIf
        if (input.Any(c => c > 127) && !input.Contains('\uFFFD'))
        {
            try
            {
                var bytes = Encoding.Latin1.GetBytes(input);
                var utf8Result = Encoding.UTF8.GetString(bytes);

                // 确保转换后没有替换字符（U+FFFD），且结果不等于原始输入
                if (!utf8Result.Contains('\uFFFD') && utf8Result != input)
                {
                    return utf8Result;
                }
            }
            catch
            {
                // ignored
            }
        }

        return input;
    }

    /// <summary>
    ///     解码编码字节序列
    /// </summary>
    /// <remarks>支持 RFC 2047 Q 编码（=XX，下划线表示空格）和 RFC 5987 百分号编码（%XX）。</remarks>
    /// <param name="input">编码后的字符串</param>
    /// <param name="escapeChar">转义前缀字符（'=' 或 '%'）</param>
    /// <returns>
    ///     <see cref="byte" /> 数组
    /// </returns>
    internal static byte[] DecodeEncodedBytes(string input, char escapeChar)
    {
        var bytes = new List<byte>();

        for (var i = 0; i < input.Length; i++)
        {
            if (input[i] == escapeChar && i + 2 < input.Length)
            {
                var hex = input.AsSpan(i + 1, 2);
                if (byte.TryParse(hex, NumberStyles.HexNumber, null, out var b))
                {
                    bytes.Add(b);
                    i += 2;
                }
                else
                {
                    bytes.Add((byte)input[i]);
                }
            }
            else if (escapeChar == '=' && input[i] == '_')
            {
                // RFC 2047 Q 编码中，下划线表示空格
                bytes.Add(0x20);
            }
            else
            {
                bytes.Add((byte)input[i]);
            }
        }

        return bytes.ToArray();
    }

    /// <summary>
    ///     获取字符编码
    /// </summary>
    /// <param name="charset">字符集名称</param>
    /// <returns>
    ///     <see cref="Encoding" />
    /// </returns>
    internal static Encoding GetEncodingSafe(string charset)
    {
        try
        {
            // 注册 CodePagesEncodingProvider，使得程序能够识别并使用 Windows 代码页中的各种编码
            EncodingUtility.Initialize();

            return Encoding.GetEncoding(charset);
        }
        catch
        {
            return Encoding.UTF8;
        }
    }

    /// <summary>
    ///     获取带颜色的文本
    /// </summary>
    /// <param name="text">文本</param>
    /// <param name="color">颜色。可选值：blue、green、yellow、red、cyan 和 gray；其他值默认为灰色。默认值为：gray</param>
    /// <param name="bold">是否加粗显示</param>
    /// <param name="italic">是否斜体显示</param>
    /// <returns>
    ///     <see cref="string" />
    /// </returns>
    internal static string GetColorText(string? text, string? color = "gray", bool bold = false, bool italic = false)
    {
        // 检查是否启用日志输出的颜色文本
        if (!HttpRemoteOptions._logColorEnabled)
        {
            return text!;
        }

        // 空检查 
        if (string.IsNullOrEmpty(text))
        {
            return text!;
        }

        // 初始化 StringBuilder 实例
        var stringBuilder = new StringBuilder();

        switch (color)
        {
            case "blue":
                stringBuilder.Append("\e[34m");
                break;
            case "green":
                stringBuilder.Append("\e[32m");
                break;
            case "yellow":
                stringBuilder.Append("\e[33m");
                break;
            case "red":
                stringBuilder.Append("\e[31m");
                break;
            case "cyan":
                stringBuilder.Append("\e[36m");
                break;
            default:
                stringBuilder.Append("\e[90m");
                break;
        }

        // 加粗处理
        if (bold && !text.StartsWith("\e[1m", StringComparison.Ordinal))
        {
            stringBuilder.Append("\e[1m");
        }

        // 斜体处理
        if (italic && !text.StartsWith("\e[3m", StringComparison.Ordinal))
        {
            stringBuilder.Append("\e[3m");
        }

        // 追加文本
        stringBuilder.Append(text);

        // 追加 ASNI 结尾符
        if (!text.EndsWith("\e[0m", StringComparison.Ordinal))
        {
            stringBuilder.Append("\e[0m");
        }

        return stringBuilder.ToString();
    }

    /// <summary>
    ///     RFC 2027 编码正则表达式
    /// </summary>
    /// <returns>
    ///     <see cref="Regex" />
    /// </returns>
    [GeneratedRegex(@"=\?(?<charset>[^?]+)\?(?<encoding>[BbQq])\?(?<text>[^?]*)\?=")]
    private static partial Regex RFC2047Regex();

    /// <summary>
    ///     RFC 2047 编码字之间的可忽略空白字符正则表达式
    /// </summary>
    /// <returns>
    ///     <see cref="Regex" />
    /// </returns>
    [GeneratedRegex(@"\?=\s+=\?")]
    private static partial Regex EncodedWordGapRegex();
}