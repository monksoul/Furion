// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Diagnostics;
using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Furion.Sandbox.Security;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 管理控制台观测数据脱敏测试
/// </summary>
/// <remarks>
/// 浏览器可读取完整异常文本，长度受缓冲上限约束。
/// 日志消息与事件负载里的令牌、口令等敏感键必须在回显前脱敏。
/// </remarks>
public sealed class FurionSandboxObservabilityRedactionTests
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
    /// 验证异常在宿主缓冲内保留完整文本
    /// </summary>
    [Test]
    public async Task RedactException_PreservesFullText()
    {
        var redacted = ObservabilityController.RedactException(new string('a', 600));

        await Assert.That(redacted).IsNotNull();
        await Assert.That(redacted!.Length).IsEqualTo(600);
        await Assert.That(redacted.EndsWith('a')).IsTrue();
    }

    /// <summary>
    /// 验证异常保留堆栈并脱敏敏感值
    /// </summary>
    [Test]
    public async Task RedactException_PreservesStack_AndRedactsSensitiveValue()
    {
        const string exception = "System.InvalidOperationException: boom token=secret-value\n   at Demo.Run() in C:\\secret\\Demo.cs:line 42";

        var redacted = ObservabilityController.RedactException(exception);

        await Assert.That(redacted).Contains("at Demo.Run()");
        await Assert.That(redacted).Contains("[redacted]");
        await Assert.That(redacted).DoesNotContain("secret-value");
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
    /// 验证日志列表返回完整异常并脱敏
    /// </summary>
    [Test]
    public async Task Logs_PreservesFullException_AndRedactsSensitiveValue()
    {
        var buffer = new FixedLogBuffer("request failed", "System.InvalidOperationException: boom token=secret-value\n   at Demo.Run()");
        var controller = new ObservabilityController(null!, buffer, null!, null!, null!, null!);

        var result = await ReadLogsAsync(controller);

        await Assert.That(result.Exception).Contains("at Demo.Run()");
        await Assert.That(result.Exception).Contains("[redacted]");
        await Assert.That(result.Exception).DoesNotContain("secret-value");
    }

    /// <summary>
    /// 固定返回一条日志的缓冲
    /// </summary>
    /// <param name="message">固定返回的日志消息</param>
    /// <param name="exception">固定返回的异常文本，默认空</param>
    private sealed class FixedLogBuffer(string message, string? exception = null) : IFurionLogBuffer
    {
        /// <inheritdoc />
        public int Count => 1;

        /// <inheritdoc />
        public (IReadOnlyList<FurionLogRecord> Items, int Total) Query(LogLevel? level, string? category, string? search, int page, int pageSize)
            => ([new FurionLogRecord(Guid.NewGuid(), DateTimeOffset.UnixEpoch, LogLevel.Error, message, "Furion.Sandbox.Tests", exception)], 1);
    }
}
