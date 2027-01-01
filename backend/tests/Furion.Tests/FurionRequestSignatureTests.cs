// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.PlatformModules;
using Furion.Web.Pipeline;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 请求完整性签名测试
/// </summary>
/// <remarks>
/// 完整性签名指用共享令牌对请求头与请求体算哈希，服务端校验一致才放行。
/// 覆盖开关、元数据、令牌与签名头缺失、时间窗口、随机串重放与请求体篡改。
/// </remarks>
public sealed class FurionRequestSignatureTests
{
    /// <summary>
    /// 验证开关关闭时直通
    /// </summary>
    [Test]
    public async Task Invoke_Disabled_PassesThrough()
    {
        var context = CreateContext();
        SetIntegrityEndpoint(context);
        await Assert.That(new FurionOptions().RequestSecurity.RequireSignature).IsTrue();

        var invoked = await InvokeAsync(context, new FurionOptions
        {
            RequestSecurity = new FurionRequestSecurityOptions
            {
                RequireSignature = false
            }
        });

        await Assert.That(invoked).IsTrue();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
    }

    /// <summary>
    /// 验证关闭请求签名开关时启动拒绝
    /// </summary>
    /// <remarks>
    /// 启动拒绝使用稳定错误码，拒绝发生在模块装配阶段。
    /// </remarks>
    [Test]
    public async Task Module_RequireSignatureDisabled_StartupRejects()
    {
        var builder = WebApplication.CreateBuilder();
        var options = new FurionOptions
        {
            RequestSecurity = new FurionRequestSecurityOptions { RequireSignature = false }
        };
        var context = new FurionModuleBuilderContext(null,
            builder.Services,
            builder.Environment,
            builder.Logging,
            builder.Configuration,
            options,
            NullLoggerFactory.Instance);

        var exception = (await Assert.That(() => new FurionRequestSignatureModule().ConfigureBuilder(context)).ThrowsExactly<FurionStartupRefusedException>())!;
        await Assert.That(FurionDefaults.BrainStartupRefusedCode).IsEqualTo("brain.startup_refused_unsafe_defaults");
        await Assert.That(exception.Reason).Contains("RequireSignature");
        await Assert.That(exception.Message).Contains("RequireSignature");
    }

    /// <summary>
    /// 验证启动后无法再关闭请求签名校验
    /// </summary>
    /// <remarks>
    /// 开关只在构造选项时设定，启动后没有公开写入口。
    /// 否则误改一次选项就会把已经生效的验签策略变成全放行。
    /// </remarks>
    [Test]
    public async Task RequireSignature_CannotBeDisabledAfterStartup()
    {
        var property = typeof(FurionRequestSecurityOptions).GetProperty(nameof(FurionRequestSecurityOptions.RequireSignature), BindingFlags.Public | BindingFlags.Instance);

        await Assert.That(property).IsNotNull();
        var setter = property!.SetMethod;
        await Assert.That(setter).IsNotNull();
        var isInitOnly = setter!.ReturnParameter.GetRequiredCustomModifiers().Any(static modifier => modifier.FullName == "System.Runtime.CompilerServices.IsExternalInit");
        await Assert.That(isInitOnly).IsTrue().Because("RequireSignature must only be assignable in the options initializer so a started host cannot be switched to fail-open");
        await Assert.That(new FurionRequestSecurityOptions().RequireSignature).IsTrue();
    }

    /// <summary>
    /// 验证未声明元数据时直通
    /// </summary>
    [Test]
    public async Task Invoke_WithoutMetadata_PassesThrough()
    {
        var context = CreateContext();

        var invoked = await InvokeAsync(context, new FurionOptions());

        await Assert.That(invoked).IsTrue();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
    }

    /// <summary>
    /// 验证缺失令牌返回完整性缺失错误码
    /// </summary>
    [Test]
    public async Task Invoke_MissingAuthorization_ReturnsIntegrityMissing()
    {
        var context = CreateContext();
        SetIntegrityEndpoint(context);

        await InvokeAsync(context, new FurionOptions());

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.signature_missing");
    }

    /// <summary>
    /// 验证缺失任一签名头返回完整性缺失错误码
    /// </summary>
    [Test]
    public async Task Invoke_MissingAnySignatureHeader_ReturnsIntegrityMissing()
    {
        foreach (var missing in new[] { "X-Furion-Timestamp", "X-Furion-Nonce", "X-Furion-Signature" })
        {
            var context = CreateContext();
            SetIntegrityEndpoint(context);
            context.Request.Headers.Authorization = "Bearer token";
            if (missing != "X-Furion-Timestamp")
            {
                context.Request.Headers["X-Furion-Timestamp"] = "1700000000";
            }

            if (missing != "X-Furion-Nonce")
            {
                context.Request.Headers["X-Furion-Nonce"] = "nonce-12345678";
            }

            if (missing != "X-Furion-Signature")
            {
                context.Request.Headers["X-Furion-Signature"] = "hmac-sha256=ab";
            }

            await InvokeAsync(context, new FurionOptions());

            await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
            await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.signature_missing");
        }
    }

    /// <summary>
    /// 验证畸形签名头返回完整性缺失错误码
    /// </summary>
    [Test]
    public async Task Invoke_MalformedHeaders_ReturnsIntegrityMissing()
    {
        var cases = new (string? Timestamp, string Nonce, string Signature)[]
        {
            ("abc", "nonce-12345678", "hmac-sha256=ab"),
            ("1700000000", "1234567", "hmac-sha256=ab"),
            ("1700000000", new string('n', 65), "hmac-sha256=ab"),
            ("1700000000", "nonce-12345678", "sha256=ab")
        };
        foreach (var (timestamp, nonce, signature) in cases)
        {
            var context = CreateContext();
            SetIntegrityEndpoint(context);
            context.Request.Headers.Authorization = "Bearer token";
            context.Request.Headers["X-Furion-Timestamp"] = timestamp;
            context.Request.Headers["X-Furion-Nonce"] = nonce;
            context.Request.Headers["X-Furion-Signature"] = signature;

            await InvokeAsync(context, new FurionOptions());

            await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
            await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.signature_missing");
        }
    }

    /// <summary>
    /// 验证过期与超前时间戳返回重放错误码
    /// </summary>
    /// <param name="offsetSeconds">相对当前时间偏移秒数</param>
    [Test]
    [Arguments(-301)]
    [Arguments(301)]
    public async Task Invoke_OutOfWindowTimestamp_ReturnsIntegrityReplay(long offsetSeconds)
    {
        var context = CreateContext();
        SetIntegrityEndpoint(context);
        var provider = new MutableTimeProvider { UtcNow = DateTimeOffset.UnixEpoch.AddDays(20_000) };
        var timestamp = provider.UtcNow.ToUnixTimeSeconds() + offsetSeconds;
        await SignAsync(context, "token", "body", timestamp, "nonce-12345678");

        await InvokeAsync(context, new FurionOptions(), provider: provider);

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.signature_replay");
    }

    /// <summary>
    /// 验证窗口内随机串重复使用返回重放错误码
    /// </summary>
    [Test]
    public async Task Invoke_ReusedNonce_ReturnsIntegrityReplay()
    {
        var nonces = new FurionRequestNonceStore();
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var first = CreateContext();
        SetIntegrityEndpoint(first);
        await SignAsync(first, "token", "body", timestamp, "nonce-12345678");
        var second = CreateContext();
        SetIntegrityEndpoint(second);
        await SignAsync(second, "token", "body", timestamp, "nonce-12345678");

        await Assert.That(await InvokeAsync(first, new FurionOptions(), nonces)).IsTrue();
        await InvokeAsync(second, new FurionOptions(), nonces);

        await Assert.That(second.Response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
        await Assert.That(await ReadErrorCodeAsync(second)).IsEqualTo("request.signature_replay");
    }

    /// <summary>
    /// 验证合法签名放行且请求体完整复位
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Invoke_ValidSignature_PassesAndRestoresBody(CancellationToken cancellationToken)
    {
        var context = CreateContext();
        SetIntegrityEndpoint(context);
        context.Request.QueryString = new QueryString("?a=1");
        await SignAsync(context, "token", "signed body", DateTimeOffset.UtcNow.ToUnixTimeSeconds(), "nonce-12345678");
        string? readBody = null;

        var middleware = new FurionRequestSignatureMiddleware(async next =>
        {
            using var reader = new StreamReader(next.Request.Body, Encoding.UTF8);
            readBody = await reader.ReadToEndAsync(cancellationToken);
        });
        await middleware.InvokeAsync(context, new FurionOptions(), new FurionRequestNonceStore());

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
        await Assert.That(readBody).IsEqualTo("signed body");
    }

    /// <summary>
    /// 验证请求体或令牌被篡改返回签名无效错误码
    /// </summary>
    [Test]
    public async Task Invoke_TamperedBodyOrToken_ReturnsIntegrityInvalid()
    {
        var tamperedBody = CreateContext();
        SetIntegrityEndpoint(tamperedBody);
        await SignAsync(tamperedBody, "token", "original", DateTimeOffset.UtcNow.ToUnixTimeSeconds(), "nonce-12345678");
        tamperedBody.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes("forged"));
        await InvokeAsync(tamperedBody, new FurionOptions());
        await Assert.That(tamperedBody.Response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
        await Assert.That(await ReadErrorCodeAsync(tamperedBody)).IsEqualTo("request.signature_invalid");

        var wrongToken = CreateContext();
        SetIntegrityEndpoint(wrongToken);
        await SignAsync(wrongToken, "token", "original", DateTimeOffset.UtcNow.ToUnixTimeSeconds(), "nonce-12345678");
        wrongToken.Request.Headers.Authorization = "Bearer other";
        await InvokeAsync(wrongToken, new FurionOptions());
        await Assert.That(wrongToken.Response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
        await Assert.That(await ReadErrorCodeAsync(wrongToken)).IsEqualTo("request.signature_invalid");
    }

    /// <summary>
    /// 验证请求体超过签名体积上限返回过大错误码
    /// </summary>
    [Test]
    public async Task Invoke_OversizedBody_ReturnsIntegrityTooLarge()
    {
        var context = CreateContext();
        SetIntegrityEndpoint(context);
        context.Request.Headers.Authorization = "Bearer token";
        context.Request.Headers["X-Furion-Timestamp"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        context.Request.Headers["X-Furion-Nonce"] = "nonce-12345678";
        context.Request.Headers["X-Furion-Signature"] = "hmac-sha256=ab";
        context.Request.Body = new MemoryStream(new byte[FurionDefaults.MaxSignedBodyBytes + 1]);

        await InvokeAsync(context, new FurionOptions());

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status413PayloadTooLarge);
        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.signature_too_large");
    }

    /// <summary>
    /// 验证共享请求体摘要与 SHA-256 一致且复位读取位置
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BodyDigest_ComputesSha256AndRestoresPosition(CancellationToken cancellationToken)
    {
        var context = CreateContext();
        var body = Encoding.UTF8.GetBytes("signed body");
        context.Request.Body = new MemoryStream(body);

        var (digest, tooLarge) = await FurionRequestBodyDigest.ComputeSha256Async(context.Request, FurionDefaults.MaxSignedBodyBytes, cancellationToken);

        await Assert.That(tooLarge).IsFalse();
        await Assert.That(digest).IsEquivalentTo(SHA256.HashData(body), CollectionOrdering.Matching);
        await Assert.That(context.Request.Body.Position).IsEqualTo(0);
    }

    /// <summary>
    /// 验证请求体超出摘要上限时返回超限且不读取内容
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BodyDigest_OverLimit_ReturnsTooLarge(CancellationToken cancellationToken)
    {
        var context = CreateContext();
        context.Request.ContentLength = FurionDefaults.MaxSignedBodyBytes + 1;
        context.Request.Body = new MemoryStream(new byte[FurionDefaults.MaxSignedBodyBytes + 1]);

        var (digest, tooLarge) = await FurionRequestBodyDigest.ComputeSha256Async(context.Request, FurionDefaults.MaxSignedBodyBytes, cancellationToken);

        await Assert.That(tooLarge).IsTrue();
        await Assert.That(digest).IsEmpty();
    }

    /// <summary>
    /// 验证空参数拒绝
    /// </summary>
    [Test]
    public async Task Invoke_NullArguments_ThrowsArgumentNullException()
    {
        var middleware = new FurionRequestSignatureMiddleware(static _ => Task.CompletedTask);

        var exception = (await Assert.That(() => middleware.InvokeAsync(null!, new FurionOptions(), new FurionRequestNonceStore())).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("context");
        var exception2 = (await Assert.That(() => middleware.InvokeAsync(new DefaultHttpContext(), null!, new FurionRequestNonceStore())).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("options");
        var exception3 = (await Assert.That(() => middleware.InvokeAsync(new DefaultHttpContext(), new FurionOptions(), null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("nonces");
    }

    /// <summary>
    /// 验证随机串消费与重放判定
    /// </summary>
    [Test]
    public async Task NonceStore_ConsumeAndReplay()
    {
        var store = new FurionRequestNonceStore(new FixedTimeProvider(DateTimeOffset.UnixEpoch));

        await Assert.That(store.TryConsume("nonce-12345678", 300)).IsFalse();
        await Assert.That(store.TryConsume("nonce-12345678", 300)).IsTrue();
        var exception = (await Assert.That(() => store.TryConsume(" ", 300)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("nonce");
    }

    /// <summary>
    /// 验证摊销清理触发
    /// </summary>
    /// <remarks>
    /// 过期项在清理点被清除，存活项保留。
    /// </remarks>
    [Test]
    public async Task NonceStore_LazyCleanup_RemovesExpiredKeepsLive()
    {
        var store = new FurionRequestNonceStore(new FixedTimeProvider(DateTimeOffset.UnixEpoch));

        await Assert.That(store.TryConsume("expired-nonce-1", 0)).IsFalse();
        await Assert.That(store.TryConsume("live-nonce-123", 300)).IsFalse();

        for (var i = 0; i < 254; i++)
        {
            await Assert.That(store.TryConsume("filler-" + i, 300)).IsFalse();
        }

        await Assert.That(store.TryConsume("expired-nonce-1", 300)).IsFalse();
        await Assert.That(store.TryConsume("live-nonce-123", 300)).IsTrue();
    }

    /// <summary>
    /// 验证随机串记录达容量上限先清过期项、仍满则拒绝
    /// </summary>
    /// <remarks>
    /// 分区容量显式设成与总容量相同，让用例只覆盖总量上限与过期回收。
    /// </remarks>
    [Test]
    public async Task NonceStore_CapacityLimit_FailsClosedAndStaysBounded()
    {
        var provider = new MutableTimeProvider { UtcNow = DateTimeOffset.UnixEpoch };
        var options = new FurionOptions();
        options.RequestSecurity.SignatureNonceCleanupInterval = 1;
        options.RequestSecurity.SignatureNoncePartitionCapacity = 2;
        var store = new FurionRequestNonceStore(provider, options, maxEntries: 2);

        await Assert.That(store.TryConsume("capacity-1", 300)).IsFalse();
        await Assert.That(store.TryConsume("capacity-2", 300)).IsFalse();
        await Assert.That(store.TryConsume("overflowing-nonce", 300)).IsTrue();
        await Assert.That(store.TryConsume("capacity-1", 300)).IsTrue();

        provider.UtcNow = DateTimeOffset.UnixEpoch.AddSeconds(601);
        await Assert.That(store.TryConsume("after-expiry", 300)).IsFalse();
        await Assert.That(store.TryConsume("after-expiry", 300)).IsTrue();
    }

    /// <summary>
    /// 验证令牌未通过认证时拒绝验签
    /// </summary>
    /// <remarks>
    /// 令牌同时是签名密钥，未认证的令牌不能作为密钥使用。
    /// </remarks>
    [Test]
    public async Task Invoke_TokenNotAuthenticated_ReturnsUnauthenticatedCode()
    {
        var context = CreateContext();
        SetIntegrityEndpoint(context);
        await SignAsync(context, FurionTestAuthentication.RejectedToken, "body", DateTimeOffset.UtcNow.ToUnixTimeSeconds(), "nonce-12345678");

        var invoked = await InvokeAsync(context, new FurionOptions());

        await Assert.That(invoked).IsFalse();
        await Assert.That(await ReadErrorCodeAsync(context)).IsEqualTo("request.signature_unauthenticated");
    }

    /// <summary>
    /// 验证超前时间戳的随机串在整个受理窗口内都判重放
    /// </summary>
    /// <remarks>
    /// 时间戳最多超前一个窗口，随机串保留两倍窗口加一秒才覆盖到受理窗口末端。
    /// </remarks>
    [Test]
    public async Task Invoke_FutureTimestamp_ReplayRejectedUntilWindowEnds()
    {
        var start = DateTimeOffset.UnixEpoch.AddDays(20_000);
        var provider = new MutableTimeProvider { UtcNow = start };
        var nonces = new FurionRequestNonceStore(provider);
        var timestamp = start.ToUnixTimeSeconds() + 300;

        var first = CreateContext();
        SetIntegrityEndpoint(first);
        await SignAsync(first, "token", "body", timestamp, "nonce-future-1");
        await Assert.That(await InvokeAsync(first, new FurionOptions(), nonces, provider)).IsTrue();

        provider.UtcNow = start.AddSeconds(400);
        var replay = CreateContext();
        SetIntegrityEndpoint(replay);
        await SignAsync(replay, "token", "body", timestamp, "nonce-future-1");

        await Assert.That(await InvokeAsync(replay, new FurionOptions(), nonces, provider)).IsFalse();
        await Assert.That(await ReadErrorCodeAsync(replay)).IsEqualTo("request.signature_replay");
    }

    /// <summary>
    /// 验证过期清扫触发后超前时间戳重放仍被拒绝
    /// </summary>
    [Test]
    public async Task Invoke_FutureTimestamp_AfterCleanupIntervalOne_ReplayRejectedAsync()
    {
        var start = DateTimeOffset.UnixEpoch.AddDays(20_000);
        var provider = new MutableTimeProvider { UtcNow = start };
        var options = new FurionOptions();
        options.RequestSecurity.SignatureNonceCleanupInterval = 1;
        var nonces = new FurionRequestNonceStore(provider, options);
        var timestamp = start.ToUnixTimeSeconds() + 300;

        var first = CreateContext();
        SetIntegrityEndpoint(first);
        await SignAsync(first, "token", "body", timestamp, "nonce-future-2");
        await Assert.That(await InvokeAsync(first, options, nonces, provider)).IsTrue();

        provider.UtcNow = start.AddSeconds(600);
        var replay = CreateContext();
        SetIntegrityEndpoint(replay);
        await SignAsync(replay, "token", "body", timestamp, "nonce-future-2");

        await Assert.That(await InvokeAsync(replay, options, nonces, provider)).IsFalse();
        await Assert.That(await ReadErrorCodeAsync(replay)).IsEqualTo("request.signature_replay");
    }

    /// <summary>
    /// 构建请求上下文
    /// </summary>
    /// <returns>请求上下文</returns>
    private static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext
        {
            RequestServices = FurionTestAuthentication.CreateServices()
        };
        context.Response.Body = new MemoryStream();
        return context;
    }

    /// <summary>
    /// 标记请求完整性端点
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    private static void SetIntegrityEndpoint(HttpContext context) => context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new FurionRequestSignatureMetadata()), "integrity"));

    /// <summary>
    /// 执行完整性中间件
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="options">大脑配置</param>
    /// <param name="nonces">随机串记录，默认空</param>
    /// <param name="provider">中间件与随机串记录共用的时钟，默认空表示系统时钟</param>
    /// <returns>是否续行</returns>
    private static async Task<bool> InvokeAsync(DefaultHttpContext context, FurionOptions options, FurionRequestNonceStore? nonces = null, TimeProvider? provider = null)
    {
        var invoked = false;
        var middleware = new FurionRequestSignatureMiddleware(_ =>
        {
            invoked = true;
            return Task.CompletedTask;
        }, provider);
        await middleware.InvokeAsync(context, options, nonces ?? new FurionRequestNonceStore(provider));
        return invoked;
    }

    /// <summary>
    /// 按规范化载荷为请求签名
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="token">签名令牌</param>
    /// <param name="body">请求体</param>
    /// <param name="timestamp">时间戳</param>
    /// <param name="nonce">一次性随机串</param>
    private static Task SignAsync(DefaultHttpContext context, string token, string body, long timestamp, string nonce)
    {
        var path = context.Request.PathBase.ToUriComponent() + context.Request.Path.ToUriComponent() + context.Request.QueryString.Value;
        var bodyHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
        var tenant = context.Request.Headers.TryGetValue(FurionDefaults.TenantHeaderName, out var tenantValues) ? tenantValues.ToString() : string.Empty;
        var payload = timestamp.ToString(CultureInfo.InvariantCulture) + "\n" + nonce + "\n" + context.Request.Method + "\n" + context.Request.Host.Value + "\n" + tenant + "\n" + (context.Request.ContentType ?? string.Empty) + "\n" + path + "\n" + bodyHash;
        var signature = "hmac-sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(payload)));
        context.Request.Headers.Authorization = "Bearer " + token;
        context.Request.Headers["X-Furion-Timestamp"] = timestamp.ToString(CultureInfo.InvariantCulture);
        context.Request.Headers["X-Furion-Nonce"] = nonce;
        context.Request.Headers["X-Furion-Signature"] = signature;
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        return Task.CompletedTask;
    }

    /// <summary>
    /// 读取响应稳定错误码
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>稳定错误码</returns>
    private static async Task<string> ReadErrorCodeAsync(DefaultHttpContext context, CancellationToken cancellationToken = default)
    {
        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: cancellationToken);
        return document.RootElement.GetProperty("code").GetString()!;
    }

    /// <summary>
    /// 请求签名测试用的固定时钟
    /// </summary>
    /// <remarks>
    /// 继承 <see cref="TimeProvider" />，当前时间固定为构造传入的时刻。
    /// 固定时刻下签名时间窗口按固定值判定。
    /// </remarks>
    /// <param name="utcNow">固定当前时间</param>
    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    /// <summary>
    /// 请求签名测试用的可推进时钟
    /// </summary>
    /// <remarks>
    /// 继承 <see cref="TimeProvider" />，当前时间可随时改写。
    /// 改写当前时间即可跨过签名时间窗口，验证过期判定。
    /// </remarks>
    private sealed class MutableTimeProvider : TimeProvider
    {
        /// <summary>
        /// 当前时间
        /// </summary>
        public DateTimeOffset UtcNow { get; set; }

        /// <inheritdoc />
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }
}
