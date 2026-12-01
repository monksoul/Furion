// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;
using Furion.Web.Responses;

namespace Furion.Tests;

/// <summary>
/// 问题详情写出测试
/// </summary>
/// <remarks>
/// 宿主注册自定义 <see cref="IProblemDetailsService" /> 时必须走原生服务。
/// 没有原生服务时回退到平台统一 JSON，字段结构不变。
/// </remarks>
public sealed class FurionProblemResponseTests
{
    /// <summary>
    /// 验证 <c>AddFurion</c> 默认注册原生问题详情服务
    /// </summary>
    [Test]
    public async Task AddFurion_RegistersNativeProblemDetailsService()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        using var app = builder.Build();

        await Assert.That(app.Services.GetService<IProblemDetailsService>()).IsNotNull();
    }

    /// <summary>
    /// 验证宿主自定义问题详情服务优先写出
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task WriteAsync_CustomProblemDetailsService_WritesThroughNativeService(CancellationToken cancellationToken)
    {
        var writer = new CustomProblemDetailsService();
        using var services = new ServiceCollection().AddSingleton<IProblemDetailsService>(writer).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = new MemoryStream();

        await FurionProblemResponse.WriteAsync(context, StatusCodes.Status403Forbidden, "plugin.denied", "Denied", cancellationToken: cancellationToken);

        await Assert.That(writer.Called).IsTrue();
        await Assert.That(ReadBody(context)).IsEqualTo("custom-problem");
    }

    /// <summary>
    /// 验证没有原生服务时回退到统一问题 JSON
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task WriteAsync_NoNativeService_FallsBackToUnifiedJson(CancellationToken cancellationToken)
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Response.Body = new MemoryStream();

        await FurionProblemResponse.WriteAsync(context, StatusCodes.Status403Forbidden, "plugin.denied", "Denied", cancellationToken: cancellationToken);

        await Assert.That(context.Response.ContentType).IsEqualTo("application/problem+json");
        await Assert.That(ReadBody(context)).Contains("\"code\":\"plugin.denied\"");
    }

    /// <summary>
    /// 读取响应正文
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>正文文本</returns>
    private static string ReadBody(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, leaveOpen: true);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// 验证校验失败拒绝映射为 400 并带字段
    /// </summary>
    [Test]
    public async Task ValidationDenial_MapsTo400WithField()
    {
        var exception = new ValidationDenialException();

        await Assert.That(FurionProblemResponse.ResolveStatusCode(exception)).IsEqualTo(400);
        await Assert.That(FurionProblemResponse.ResolveDetails(exception)).IsNotNull()
            .Because("a validation denial must expose its field in the problem details");
    }

    /// <summary>
    /// 携带校验失败拒绝的业务异常
    /// </summary>
    private sealed class ValidationDenialException() : FurionException(
        "user.password_policy",
        "The password does not satisfy the identity password policy.",
        details: FurionResourceDenial.Validation("password"));

    /// <summary>
    /// 自定义问题详情服务
    /// </summary>
    private sealed class CustomProblemDetailsService : IProblemDetailsService
    {
        /// <summary>
        /// 是否被调用
        /// </summary>
        public bool Called { get; private set; }

        /// <inheritdoc />
        public async ValueTask<bool> TryWriteAsync(ProblemDetailsContext context)
        {
            Called = true;
            context.HttpContext.Response.ContentType = "application/custom-problem";
            await context.HttpContext.Response.WriteAsync("custom-problem");
            return true;
        }

        /// <inheritdoc />
        public async ValueTask WriteAsync(ProblemDetailsContext context) => _ = await TryWriteAsync(context);
    }
}
