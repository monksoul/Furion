// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 互调调用方白名单校验的测试
/// </summary>
/// <remarks>
/// 白名单未声明的调用方直接拒绝，不读取请求体。
/// </remarks>
public sealed class FurionPluginInteropCallerGuardTests
{
    /// <summary>
    /// 验证白名单外的调用方在读取请求体之前被拒绝
    /// </summary>
    [Test]
    public async Task CallerOutsideAllowList_IsRejectedBeforeBodyRead()
    {
        var body = new ReadTrackingStream(Encoding.UTF8.GetBytes("payload"));
        var context = CreateContext(body, ["trusted-plugin"]);

        await InvokeAsync(context);

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.plugin_call_denied");
        await Assert.That(body.WasRead).IsFalse()
            .Because("a caller the endpoint does not declare must not make the host read and hash the request body.");
    }

    /// <summary>
    /// 验证白名单内的调用方仍按签名校验
    /// </summary>
    [Test]
    public async Task CallerInsideAllowList_StillRequiresValidSignature()
    {
        var body = new ReadTrackingStream(Encoding.UTF8.GetBytes("payload"));
        var context = CreateContext(body, ["trusted-plugin"]);
        context.Request.Headers[FurionDefaults.PluginCallCallerHeader] = "trusted-plugin";

        await InvokeAsync(context);

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.plugin_call_invalid");
        await Assert.That(body.WasRead).IsTrue()
            .Because("a declared caller must still have its request body verified against the signature.");
    }

    /// <summary>
    /// 执行互调验签中间件
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    private static async Task InvokeAsync(DefaultHttpContext context)
    {
        var middleware = new FurionPluginCallSignatureMiddleware(_ => Task.CompletedTask);
        await middleware.InvokeAsync(context, new FurionPluginCallKey(),
            new FurionPluginCallNonceStore(new FurionRequestNonceStore()), new FurionPluginCallDepth(), new FurionOptions());
    }

    /// <summary>
    /// 构建带互调头的请求上下文
    /// </summary>
    /// <param name="body">请求体流</param>
    /// <param name="allowedCallers">端点声明的调用方白名单</param>
    /// <returns>请求上下文</returns>
    private static DefaultHttpContext CreateContext(Stream body, IReadOnlyList<string> allowedCallers)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = FurionTestAuthentication.CreateServices()
        };
        context.Response.Body = new MemoryStream();
        context.Request.Method = "GET";
        context.Request.Path = "/furion/demo/api";
        context.Request.Body = body;
        context.Request.Headers[FurionDefaults.PluginCallCallerHeader] = "evil-plugin";
        context.Request.Headers[FurionDefaults.PluginCallTimestampHeader] =
            DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        context.Request.Headers[FurionDefaults.PluginCallNonceHeader] = new string('b', FurionDefaults.PluginCallNonceBytes * 2);
        context.Request.Headers[FurionDefaults.PluginCallDepthHeader] = "1";
        context.Request.Headers[FurionDefaults.PluginCallSignatureHeader] = FurionDefaults.PluginCallSignaturePrefix + new string('a', 64);
        context.SetEndpoint(new Endpoint(null,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata("demo", InteropCallers: allowedCallers)), "demo"));
        return context;
    }

    /// <summary>
    /// 读取响应稳定错误码
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>稳定错误码</returns>
    private static async Task<string> ReadErrorCodeAsync(DefaultHttpContext context)
    {
        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        return document.RootElement.GetProperty("code").GetString()!;
    }

    /// <summary>
    /// 记录是否被读取的请求体流
    /// </summary>
    /// <param name="content">请求体内容</param>
    private sealed class ReadTrackingStream(byte[] content) : Stream
    {
        /// <summary>
        /// 内层内容流
        /// </summary>
        private readonly MemoryStream _inner = new(content);

        /// <summary>
        /// 是否被读取过
        /// </summary>
        public bool WasRead { get; private set; }

        /// <inheritdoc />
        public override bool CanRead => true;

        /// <inheritdoc />
        public override bool CanSeek => true;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => _inner.Length;

        /// <inheritdoc />
        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        /// <inheritdoc />
        public override void Flush() => _inner.Flush();

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count)
        {
            WasRead = true;
            return _inner.Read(buffer, offset, count);
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
