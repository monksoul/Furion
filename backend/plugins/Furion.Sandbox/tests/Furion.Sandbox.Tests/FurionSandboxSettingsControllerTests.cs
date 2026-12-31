// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Configuration;
using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text.Json;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 运行时配置读写控制器测试
/// </summary>
public sealed class FurionSandboxSettingsControllerTests
{
    /// <summary>
    /// 验证检视返回分层配置项且机密键值为空
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task List_ReturnsEntriesWithSecretValuesMasked(CancellationToken cancellationToken)
    {
        var controller = new SettingsController(new StubSettingsAdministration(), new HttpContextAccessor());

        var result = await controller.List(null, cancellationToken);

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxSettingsResult>())!;
        await Assert.That(body.Storage).IsEqualTo("file");
        await Assert.That(body.Entries).Count().IsEqualTo(2);
        await Assert.That(body.Entries[1].IsSecret).IsTrue();
        await Assert.That(body.Entries[1].Value).IsNull();
        await Assert.That(body.Entries[0].IsConfigured).IsTrue();
        await Assert.That(body.Entries[1].IsConfigured).IsFalse();
        await Assert.That(body.Entries[0].IsOverridden).IsFalse();
        await Assert.That(body.Entries[0].Origin).IsEqualTo("Memory");
    }

    /// <summary>
    /// 验证内存保存方式返回 <c>memory</c> 存储标识
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task List_MemoryPersistence_ReportsMemoryStorage(CancellationToken cancellationToken)
    {
        var controller = new SettingsController(new StubSettingsAdministration { Persistence = FurionConfigurationPersistence.Memory }, new HttpContextAccessor());

        var result = await controller.List(null, cancellationToken);

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxSettingsResult>())!;
        await Assert.That(body.Storage).IsEqualTo("memory");
    }

    /// <summary>
    /// 验证可用时写入调用管理面并返回已变更
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_Available_CallsSetAndReturnsChanged(CancellationToken cancellationToken)
    {
        var stub = new StubSettingsAdministration();
        var controller = new SettingsController(stub, new HttpContextAccessor());

        var result = await controller.Write("Alpha", JsonSerializer.SerializeToElement(new { value = "2" }), cancellationToken);

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxSettingsWriteResult>())!;
        await Assert.That(body.Changed).IsTrue();
        await Assert.That(body.Note).Contains("restart");
        await Assert.That(stub.Sets).HasSingleItem();
        await Assert.That(stub.Sets[0].Key).IsEqualTo("Alpha");
        await Assert.That(stub.Sets[0].Value).IsEqualTo("2");
    }

    /// <summary>
    /// 验证内存存储写入说明重启后会丢失
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_MemoryPersistence_NoteMentionsRestartLoss(CancellationToken cancellationToken)
    {
        var stub = new StubSettingsAdministration { Persistence = FurionConfigurationPersistence.Memory };
        var controller = new SettingsController(stub, new HttpContextAccessor());

        var result = await controller.Write("Alpha", JsonSerializer.SerializeToElement(new { value = "2" }), cancellationToken);

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxSettingsWriteResult>())!;
        await Assert.That(body.Note).Contains("memory");
        await Assert.That(body.Note).Contains("restart");
    }

    /// <summary>
    /// 验证写入与移除各记一条管理审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_WritesAdministrationAudit(CancellationToken cancellationToken)
    {
        var stub = new StubSettingsAdministration();
        var loggerFactory = new CapturingLoggerFactory();
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(ClaimTypes.Name, "operator-1")], "test"))
        };
        var controller = new SettingsController(stub, new HttpContextAccessor { HttpContext = context }, loggerFactory);

        await controller.Write("Alpha", JsonSerializer.SerializeToElement(new { value = "2" }), cancellationToken);
        await controller.Write("Alpha", JsonSerializer.SerializeToElement(new { value = (string?)null }), cancellationToken);

        var messages = loggerFactory.Messages("Furion.Sandbox.Administration.Audit");
        await Assert.That(messages).Count().IsEqualTo(2);
        await Assert.That(messages[0]).Contains("write");
        await Assert.That(messages[0]).Contains("Alpha");
        await Assert.That(messages[0]).Contains("operator-1");
        await Assert.That(messages[1]).Contains("remove");
    }

    /// <summary>
    /// 验证空请求体拒绝写入且不调用管理面
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_NullBody_ThrowsInvalidRequest(CancellationToken cancellationToken)
    {
        var stub = new StubSettingsAdministration();
        var controller = new SettingsController(stub, new HttpContextAccessor());

        var exception = (await Assert.That(async () => await controller.Write("Alpha", default, cancellationToken)).ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo("configuration.invalid_request");
        await Assert.That(stub.Sets).IsEmpty();
    }

    /// <summary>
    /// 验证缺少 <c>value</c> 属性时拒绝写入且不调用管理面
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_EmptyObject_ThrowsInvalidRequest(CancellationToken cancellationToken)
    {
        var stub = new StubSettingsAdministration();
        var controller = new SettingsController(stub, new HttpContextAccessor());

        var exception = (await Assert.That(async () => await controller.Write("Alpha", JsonSerializer.SerializeToElement(new { }), cancellationToken)).ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo("configuration.invalid_request");
        await Assert.That(stub.Sets).IsEmpty();
    }

    /// <summary>
    /// 验证不可用时写入返回 503 且不调用管理面
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_Unavailable_Returns503(CancellationToken cancellationToken)
    {
        var stub = new StubSettingsAdministration { IsAvailable = false };
        var controller = new SettingsController(stub, new HttpContextAccessor());

        var result = await controller.Write("Alpha", JsonSerializer.SerializeToElement(new { value = "2" }), cancellationToken);

        var objectResult = (await Assert.That(result).IsTypeOf<ObjectResult>())!;
        await Assert.That(objectResult.StatusCode).IsEqualTo(503);
        var body = (await Assert.That(objectResult.Value).IsTypeOf<FurionSandboxSettingsWriteResult>())!;
        await Assert.That(body.Changed).IsFalse();
        await Assert.That(body.Note).IsNotEmpty();
        await Assert.That(stub.Sets).IsEmpty();
    }
}

/// <summary>
/// 测试用全局配置管理面桩
/// </summary>
internal sealed class StubSettingsAdministration : IFurionConfigurationAdministration
{
    /// <inheritdoc />
    public bool IsAvailable { get; set; } = true;

    /// <inheritdoc />
    public FurionConfigurationPersistence Persistence { get; set; } = FurionConfigurationPersistence.File;

    /// <summary>
    /// 已记录的写入调用
    /// </summary>
    public List<(string Key, string? Value, bool IsSecret)> Sets { get; } = [];

    /// <inheritdoc />
    public Task<IReadOnlyList<FurionConfigurationEntry>> InspectAsync(string? section = null, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<FurionConfigurationEntry> rows =
        [
            new FurionConfigurationEntry("Alpha", "1", false, true, false, "MemoryConfigurationProvider", "Memory"),
            new FurionConfigurationEntry("Alpha:Token", null, true, false, false, "MemoryConfigurationProvider", "Memory")
        ];
        return Task.FromResult(rows);
    }

    /// <inheritdoc />
    public Task<bool> SetAsync(string key, string? value, bool isSecret = false, CancellationToken cancellationToken = default)
    {
        Sets.Add((key, value, isSecret));
        return Task.FromResult(true);
    }
}

/// <summary>
/// 记录日志消息的日志工厂
/// </summary>
internal sealed class CapturingLoggerFactory : ILoggerFactory
{
    /// <summary>
    /// 各类别的日志消息
    /// </summary>
    private readonly ConcurrentDictionary<string, List<string>> _messages = new(StringComparer.Ordinal);

    /// <summary>
    /// 取某个类别的日志消息
    /// </summary>
    /// <param name="category">类别名称</param>
    /// <returns>日志消息</returns>
    public IReadOnlyList<string> Messages(string category) => _messages.TryGetValue(category, out var list) ? list : [];

    /// <inheritdoc />
    public void AddProvider(ILoggerProvider provider)
    {
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, _messages);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    /// <summary>
    /// 记录消息的日志器
    /// </summary>
    /// <param name="category">类别名称</param>
    /// <param name="messages">消息存储</param>
    private sealed class CapturingLogger(string category, ConcurrentDictionary<string, List<string>> messages) : ILogger
    {
        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => messages.GetOrAdd(category, static _ => []).Add(formatter(state, exception));
    }
}
