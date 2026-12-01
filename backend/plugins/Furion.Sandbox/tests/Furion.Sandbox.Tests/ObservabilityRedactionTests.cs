// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Diagnostics;
using Furion.Sandbox.Controllers;
using Furion.Sandbox.Security;
using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 管理控制台观测数据脱敏测试
/// </summary>
/// <remarks>
/// 浏览器只拿到异常首行摘要，堆栈不外露。
/// 日志消息与事件负载里的令牌、口令等敏感键必须在回显前脱敏。
/// </remarks>
public sealed class ObservabilityRedactionTests
{
    /// <summary>
    /// 验证日志消息里的 <c>Authorization</c> 头被脱敏
    /// </summary>
    [Test]
    public async Task Logs_RedactsAuthorizationHeader_InMessage()
    {
        var buffer = new FixedLogBuffer("GET /api/orders failed: Authorization: Bearer abc.def.ghi");
        var controller = new ObservabilityController(null!, buffer, null!, null!, null!, null!);

        var result = await ReadLogsAsync(controller);

        await Assert.That(result.Message).Contains("[redacted]");
        await Assert.That(result.Message).DoesNotContain("abc.def.ghi");
    }

    /// <summary>
    /// 验证日志消息里的口令键值被脱敏
    /// </summary>
    [Test]
    public async Task Logs_RedactsPasswordValue_InMessage()
    {
        var buffer = new FixedLogBuffer("login body {\"username\":\"alice\",\"password\":\"p@ssw0rd\"}");
        var controller = new ObservabilityController(null!, buffer, null!, null!, null!, null!);

        var result = await ReadLogsAsync(controller);

        await Assert.That(result.Message).DoesNotContain("p@ssw0rd");
        await Assert.That(result.Message).Contains("\"username\":\"alice\"");
    }

    /// <summary>
    /// 验证消息与负载里的令牌被脱敏
    /// </summary>
    [Test]
    public async Task Redact_RedactsSensitiveData_InMessageAndPayload()
    {
        var message = FurionSandboxRedaction.Redact("callback failed with token=abc123");
        var payload = FurionSandboxRedaction.Redact("{\"refreshToken\":\"r1\",\"user\":\"alice\"}");

        await Assert.That(message).DoesNotContain("abc123");
        await Assert.That(payload).DoesNotContain("r1");
        await Assert.That(payload).Contains("alice");
    }

    /// <summary>
    /// 读取日志列表第一行
    /// </summary>
    /// <param name="controller">观测控制器</param>
    /// <returns>第一行日志</returns>
    private static async Task<FurionSandboxLogRow> ReadLogsAsync(ObservabilityController controller)
    {
        var result = controller.Logs(null, null, 1);
        var ok = (await Assert.That(result).IsTypeOf<OkObjectResult>())!;
        var body = (await Assert.That(ok.Value).IsTypeOf<FurionSandboxLogListRow>())!;
        return body.Items[0];
    }

    /// <summary>
    /// 验证异常摘要截断后总长不超过 512 字符
    /// </summary>
    /// <remarks>
    /// 省略号也计入 512 字符上限。
    /// </remarks>
    [Test]
    public async Task RedactException_TruncatesTo512IncludingEllipsis()
    {
        var redacted = ObservabilityController.RedactException(new string('a', 600));

        await Assert.That(redacted).IsNotNull();
        await Assert.That(redacted!.Length).IsLessThanOrEqualTo(512);
        await Assert.That(redacted.EndsWith('…')).IsTrue();
    }

    /// <summary>
    /// 验证异常只保留首行摘要并去掉堆栈
    /// </summary>
    [Test]
    public async Task RedactException_KeepsFirstLine_AndDropsStack()
    {
        const string exception = "System.InvalidOperationException: boom\n   at Demo.Run() in C:\\secret\\Demo.cs:line 42";

        var redacted = ObservabilityController.RedactException(exception);

        await Assert.That(redacted).IsEqualTo("boom");
        await Assert.That(redacted).DoesNotContain("Demo.Run");
    }

    /// <summary>
    /// 验证异常文本为空或只含空白时返回空
    /// </summary>
    [Test]
    public async Task RedactException_NullOrWhitespace_ReturnsNull()
    {
        await Assert.That(ObservabilityController.RedactException(null)).IsNull();
        await Assert.That(ObservabilityController.RedactException("   ")).IsNull();
    }

    /// <summary>
    /// 固定返回一条日志的缓冲
    /// </summary>
    /// <param name="message">固定返回的日志消息</param>
    private sealed class FixedLogBuffer(string message) : IFurionLogBuffer
    {
        /// <inheritdoc />
        public int Count => 1;

        /// <inheritdoc />
        public (IReadOnlyList<FurionLogRecord> Items, int Total) Query(LogLevel? level, string? category, string? search, int page, int pageSize)
            => ([new FurionLogRecord(Guid.NewGuid(), DateTimeOffset.UnixEpoch, LogLevel.Error, message, "Furion.Sandbox.Tests", null)], 1);
    }
}
