// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Configuration;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using System.Text.Json;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 插件配置节读写控制器测试
/// </summary>
public sealed class FurionSandboxPluginConfigurationControllerTests
{
    /// <summary>
    /// 验证读取返回文档与存储标识
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Read_KnownPlugin_ReturnsDocument(CancellationToken cancellationToken)
    {
        var controller = new PluginConfigurationController(BuildAdministration(), new StubPluginConfigurationAdministration(), new HttpContextAccessor());

        var result = await controller.Read("demo-plugin", cancellationToken);

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginConfigurationResult>())!;
        await Assert.That(body.PluginId).IsEqualTo("demo-plugin");
        await Assert.That(body.Storage).IsEqualTo("file");
        await Assert.That(body.SecretKeys).IsEquivalentTo(["Password"]);
        await Assert.That(body.Json).Contains("smtp.example.com");
    }

    /// <summary>
    /// 验证读取未知插件返回 404
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Read_UnknownPlugin_Returns404(CancellationToken cancellationToken)
    {
        var controller = new PluginConfigurationController(BuildAdministration(), new StubPluginConfigurationAdministration(), new HttpContextAccessor());

        var result = await controller.Read("absent", cancellationToken);

        await Assert.That(result).IsTypeOf<NotFoundResult>();
    }

    /// <summary>
    /// 验证写入调用管理面并返回已变更
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_KnownPlugin_CallsAdministration(CancellationToken cancellationToken)
    {
        var stub = new StubPluginConfigurationAdministration();
        var controller = new PluginConfigurationController(BuildAdministration(), stub, new HttpContextAccessor());

        var result = await controller.Write("demo-plugin", JsonSerializer.SerializeToElement(new { json = "{ \"Host\": \"mail.internal\" }" }), cancellationToken);

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxPluginConfigurationWriteResult>())!;
        await Assert.That(body.Changed).IsTrue();
        await Assert.That(stub.Writes).HasSingleItem();
        await Assert.That(stub.Writes[0].PluginId).IsEqualTo("demo-plugin");
        await Assert.That(stub.Writes[0].Json).IsEqualTo("{ \"Host\": \"mail.internal\" }");
    }

    /// <summary>
    /// 验证写入未知插件返回 404 且不调用管理面
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_UnknownPlugin_Returns404(CancellationToken cancellationToken)
    {
        var stub = new StubPluginConfigurationAdministration();
        var controller = new PluginConfigurationController(BuildAdministration(), stub, new HttpContextAccessor());

        var result = await controller.Write("absent", JsonSerializer.SerializeToElement(new { json = "{}" }), cancellationToken);

        await Assert.That(result).IsTypeOf<NotFoundResult>();
        await Assert.That(stub.Writes).IsEmpty();
    }

    /// <summary>
    /// 验证不可用时写入返回 503 且不调用管理面
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_Unavailable_Returns503(CancellationToken cancellationToken)
    {
        var stub = new StubPluginConfigurationAdministration { IsAvailable = false };
        var controller = new PluginConfigurationController(BuildAdministration(), stub, new HttpContextAccessor());

        var result = await controller.Write("demo-plugin", JsonSerializer.SerializeToElement(new { json = "{}" }), cancellationToken);

        var objectResult = (await Assert.That(result).IsTypeOf<ObjectResult>())!;
        await Assert.That(objectResult.StatusCode).IsEqualTo(StatusCodes.Status503ServiceUnavailable);
        await Assert.That(stub.Writes).IsEmpty();
    }

    /// <summary>
    /// 验证请求体缺 <c>json</c> 属性时拒绝写入
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_MissingJsonProperty_ThrowsInvalidRequest(CancellationToken cancellationToken)
    {
        var stub = new StubPluginConfigurationAdministration();
        var controller = new PluginConfigurationController(BuildAdministration(), stub, new HttpContextAccessor());

        var exception = (await Assert.That(async () => await controller.Write("demo-plugin", JsonSerializer.SerializeToElement(new { }), cancellationToken)).ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo("configuration.invalid_request");
        await Assert.That(stub.Writes).IsEmpty();
    }

    /// <summary>
    /// 验证文档超长返回 413 且不调用管理面
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_OversizedDocument_Returns413(CancellationToken cancellationToken)
    {
        var stub = new StubPluginConfigurationAdministration();
        var controller = new PluginConfigurationController(BuildAdministration(), stub, new HttpContextAccessor());
        var json = new string('a', FurionDefaults.MaxPluginConfigurationDocumentLength + 1);

        var result = await controller.Write("demo-plugin", JsonSerializer.SerializeToElement(new { json }), cancellationToken);

        await Assert.That(((ContentResult)result).StatusCode).IsEqualTo(StatusCodes.Status413PayloadTooLarge);
        await Assert.That(stub.Writes).IsEmpty();
    }

    /// <summary>
    /// 验证非进程内插件读写都返回 409 且不调用管理面
    /// </summary>
    /// <param name="shape">插件形状</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments(FurionPluginShape.Process)]
    [Arguments(FurionPluginShape.Frontend)]
    public async Task NonInProcessPlugin_Returns409(FurionPluginShape shape, CancellationToken cancellationToken)
    {
        var stub = new StubPluginConfigurationAdministration();
        var controller = new PluginConfigurationController(BuildAdministration(shape), stub, new HttpContextAccessor());

        var read = await controller.Read("demo-plugin", cancellationToken);
        var write = await controller.Write("demo-plugin", JsonSerializer.SerializeToElement(new { json = "{}" }), cancellationToken);

        await Assert.That(((ObjectResult)read).StatusCode).IsEqualTo(StatusCodes.Status409Conflict);
        await Assert.That(((ObjectResult)write).StatusCode).IsEqualTo(StatusCodes.Status409Conflict);
        await Assert.That(stub.Writes).IsEmpty();
    }

    /// <summary>
    /// 验证写入记一条管理审计
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_WritesAdministrationAudit(CancellationToken cancellationToken)
    {
        var loggerFactory = new CapturingLoggerFactory();
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "operator-1")], "test"))
        };
        var controller = new PluginConfigurationController(BuildAdministration(), new StubPluginConfigurationAdministration(), new HttpContextAccessor { HttpContext = context }, loggerFactory);

        _ = await controller.Write("demo-plugin", JsonSerializer.SerializeToElement(new { json = "{}" }), cancellationToken);

        var messages = loggerFactory.Messages("Furion.Sandbox.Administration.Audit");
        await Assert.That(messages).Count().IsEqualTo(1);
        await Assert.That(messages[0]).Contains("demo-plugin");
        await Assert.That(messages[0]).Contains("operator-1");
    }

    /// <summary>
    /// 构建只含一个运行中插件的管理面桩
    /// </summary>
    /// <param name="shape">插件形状，默认进程内</param>
    /// <returns>插件管理面桩</returns>
    private static StubPluginAdministration BuildAdministration(FurionPluginShape shape = FurionPluginShape.InProcess)
    {
        var manifest = new FurionPluginManifest { Id = "demo-plugin", Name = "Demo", Version = "1.0.0", Shape = shape };
        return new StubPluginAdministration
        {
            RunningRecords =
            [
                new FurionPluginRecord
                {
                    PluginId = "demo-plugin",
                    Manifest = manifest,
                    State = FurionPluginState.Enabled,
                    InstallPath = "/opt/plugins/demo-plugin",
                    InstalledAtUtc = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)
                }
            ]
        };
    }
}

/// <summary>
/// 测试用插件配置节管理面桩
/// </summary>
internal sealed class StubPluginConfigurationAdministration : IFurionPluginConfigurationAdministration
{
    /// <inheritdoc />
    public bool IsAvailable { get; set; } = true;

    /// <inheritdoc />
    public FurionConfigurationPersistence Persistence { get; set; } = FurionConfigurationPersistence.File;

    /// <summary>
    /// 已记录的写入调用
    /// </summary>
    public List<(string PluginId, string Json)> Writes { get; } = [];

    /// <inheritdoc />
    public Task<FurionPluginConfigurationDocument> ReadAsync(string pluginId, CancellationToken cancellationToken = default) =>
        Task.FromResult(new FurionPluginConfigurationDocument(pluginId, "{\n  \"Host\": \"smtp.example.com\",\n  \"Password\": null\n}", ["Password"]));

    /// <inheritdoc />
    public Task<int> WriteAsync(string pluginId, string json, CancellationToken cancellationToken = default)
    {
        Writes.Add((pluginId, json));
        return Task.FromResult(1);
    }
}
