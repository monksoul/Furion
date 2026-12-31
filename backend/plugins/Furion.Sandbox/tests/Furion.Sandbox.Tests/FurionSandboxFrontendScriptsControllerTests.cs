// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Configuration;
using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Furion.Web.Frontend;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 前端脚本注入控制器测试
/// </summary>
public sealed class FurionSandboxFrontendScriptsControllerTests
{
    /// <summary>
    /// 验证读取返回位置文本与存储形态
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Read_MapsItemsAndStorage(CancellationToken cancellationToken)
    {
        var controller = new FrontendScriptsController(
            new StubFrontendScriptAdministration
            {
                Scripts =
                [
                    new FurionFrontendScript("<script>global()</script>", FurionFrontendScriptPlacement.Head, null, "全局统计"),
                    new FurionFrontendScript("<script>body()</script>", FurionFrontendScriptPlacement.Body, "demo"),
                ]
            },
            new StubConfigurationAdministration(),
            new HttpContextAccessor());

        var result = await controller.Read(cancellationToken);

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxFrontendScriptsResult>())!;
        await Assert.That(body.Storage).IsEqualTo("file");
        await Assert.That(body.Items.Count).IsEqualTo(2);
        await Assert.That(body.Items[0].Placement).IsEqualTo("head");
        await Assert.That(body.Items[0].Title).IsEqualTo("全局统计");
        await Assert.That(body.Items[1].Placement).IsEqualTo("body");
        await Assert.That(body.Items[1].TargetPluginId).IsEqualTo("demo");
        await Assert.That(body.Items[1].Title).IsNull();
    }

    /// <summary>
    /// 验证写入把请求项交给管理面
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_PassesItemsToAdministration(CancellationToken cancellationToken)
    {
        var stub = new StubFrontendScriptAdministration { ChangeCount = 3 };
        var controller = new FrontendScriptsController(stub, new StubConfigurationAdministration(), new HttpContextAccessor());

        var result = await controller.Write(new FurionSandboxFrontendScriptsWriteRequest(
        [
            new FurionSandboxFrontendScriptInput("demo", "body", "<script>body()</script>", "统计"),
        ]), cancellationToken);

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxFrontendScriptsWriteResult>())!;
        await Assert.That(body.Changed).IsTrue();
        await Assert.That(body.ChangedKeys).IsEqualTo(3);
        await Assert.That(stub.Written.Count).IsEqualTo(1);
        await Assert.That(stub.Written[0].Placement).IsEqualTo(FurionFrontendScriptPlacement.Body);
        await Assert.That(stub.Written[0].TargetPluginId).IsEqualTo("demo");
        await Assert.That(stub.Written[0].Title).IsEqualTo("统计");
    }

    /// <summary>
    /// 验证不可用时写入返回 503
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_Unavailable_Returns503(CancellationToken cancellationToken)
    {
        var stub = new StubFrontendScriptAdministration { IsAvailable = false };
        var controller = new FrontendScriptsController(stub, new StubConfigurationAdministration(), new HttpContextAccessor());

        var result = await controller.Write(new FurionSandboxFrontendScriptsWriteRequest([]), cancellationToken);

        var objectResult = (await Assert.That(result).IsTypeOf<ObjectResult>())!;
        await Assert.That(objectResult.StatusCode).IsEqualTo(StatusCodes.Status503ServiceUnavailable);
        await Assert.That(stub.Written).IsEmpty();
    }

    /// <summary>
    /// 验证缺少 items 或加入位置非法时拒绝写入
    /// </summary>
    /// <param name="placement">插入位置文本</param>
    /// <param name="hasItems">是否存在 items 数组</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments(null, false)]
    [Arguments(null, true)]
    [Arguments(" ", true)]
    [Arguments("sidebar", true)]
    public async Task Write_InvalidRequest_ThrowsInvalidRequest(string? placement, bool hasItems, CancellationToken cancellationToken)
    {
        var stub = new StubFrontendScriptAdministration();
        var controller = new FrontendScriptsController(stub, new StubConfigurationAdministration(), new HttpContextAccessor());
        var request = hasItems
            ? new FurionSandboxFrontendScriptsWriteRequest([new FurionSandboxFrontendScriptInput(null, placement, "<script>x()</script>")])
            : new FurionSandboxFrontendScriptsWriteRequest(null);

        var exception = (await Assert.That(async () => await controller.Write(request, cancellationToken)).ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionConfigurationException.InvalidRequestCode);
        await Assert.That(stub.Written).IsEmpty();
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
        var controller = new FrontendScriptsController(new StubFrontendScriptAdministration(), new StubConfigurationAdministration(), new HttpContextAccessor { HttpContext = context }, loggerFactory);

        _ = await controller.Write(new FurionSandboxFrontendScriptsWriteRequest(
        [
            new FurionSandboxFrontendScriptInput(null, "head", "<script>x()</script>"),
        ]), cancellationToken);

        var messages = loggerFactory.Messages("Furion.Sandbox.Administration.Audit");
        await Assert.That(messages).Count().IsEqualTo(1);
        await Assert.That(messages[0]).Contains("operator-1");
    }

    /// <summary>
    /// 前端脚本注入管理面测试桩
    /// </summary>
    private sealed class StubFrontendScriptAdministration : IFurionFrontendScriptAdministration
    {
        /// <summary>
        /// 是否可用
        /// </summary>
        public bool IsAvailable { get; init; } = true;

        /// <summary>
        /// 读取时返回的脚本
        /// </summary>
        public IReadOnlyList<FurionFrontendScript> Scripts { get; init; } = [];

        /// <summary>
        /// 写入时返回的改动键数
        /// </summary>
        public int ChangeCount { get; init; }

        /// <summary>
        /// 最近一次写入的脚本
        /// </summary>
        public IReadOnlyList<FurionFrontendScript> Written { get; private set; } = [];

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionFrontendScript>> ReadAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Scripts);

        /// <inheritdoc />
        public Task<int> ReplaceAsync(IReadOnlyList<FurionFrontendScript> scripts, CancellationToken cancellationToken = default)
        {
            Written = scripts;
            return Task.FromResult(ChangeCount);
        }
    }

    /// <summary>
    /// 全局配置管理面测试桩
    /// </summary>
    private sealed class StubConfigurationAdministration : IFurionConfigurationAdministration
    {
        /// <inheritdoc />
        public bool IsAvailable => true;

        /// <inheritdoc />
        public FurionConfigurationPersistence Persistence => FurionConfigurationPersistence.File;

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionConfigurationEntry>> InspectAsync(string? section = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FurionConfigurationEntry>>([]);

        /// <inheritdoc />
        public Task<bool> SetAsync(string key, string? value, bool isSecret = false, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);
    }
}
