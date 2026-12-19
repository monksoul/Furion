// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 模块装配快照端点测试
/// </summary>
public sealed class FurionSandboxCompositionControllerTests
{
    /// <summary>
    /// 验证装配顺序与服务注册被映射为不引用类型对象的响应行
    /// </summary>
    [Test]
    public async Task Composition_MapsStepsAndServices()
    {
        var step = new FurionModuleStep(
            3,
            "Demo.HostModule",
            "Demo.Host",
            "demo",
            FurionModuleSource.Plugin,
            ["Demo.BaseModule"],
            ["Demo.TailModule"]);
        var registration = new FurionServiceRegistration(
            "Demo.IService",
            "Demo.Service",
            ServiceLifetime.Scoped,
            FurionModuleSource.Host,
            2,
            "Demo.Abstractions");
        var snapshot = new StubModuleSnapshot([step], [registration]);
        var controller = new CompositionController(snapshot);

        var result = controller.Composition();

        var ok = (await Assert.That(result).IsTypeOf<OkObjectResult>())!;
        var body = (await Assert.That(ok.Value).IsTypeOf<FurionSandboxCompositionRow>())!;
        var module = (await Assert.That(body.Modules).HasSingleItem())!;
        await Assert.That(module.Index).IsEqualTo(3);
        await Assert.That(module.ModuleTypeName).IsEqualTo("Demo.HostModule");
        await Assert.That(module.PluginId).IsEqualTo("demo");
        await Assert.That(module.Source).IsEqualTo("plugin");
        await Assert.That(module.AfterTypeNames).Contains("Demo.BaseModule");
        await Assert.That(module.BeforeTypeNames).Contains("Demo.TailModule");
        var service = (await Assert.That(body.Services).HasSingleItem())!;
        await Assert.That(service.ServiceTypeName).IsEqualTo("Demo.IService");
        await Assert.That(service.ServiceAssemblyName).IsEqualTo("Demo.Abstractions");
        await Assert.That(service.ImplementationTypeName).IsEqualTo("Demo.Service");
        await Assert.That(service.Lifetime).IsEqualTo("scoped");
        await Assert.That(service.Source).IsEqualTo("host");
        await Assert.That(service.Count).IsEqualTo(2);
    }

    /// <summary>
    /// 测试用模块装配快照
    /// </summary>
    /// <param name="modules">装配步骤</param>
    /// <param name="services">服务注册</param>
    private sealed class StubModuleSnapshot(
        IReadOnlyList<FurionModuleStep> modules,
        IReadOnlyList<FurionServiceRegistration> services) : IFurionModuleSnapshot
    {
        /// <inheritdoc />
        public IReadOnlyList<FurionModuleStep> GetModules() => modules;

        /// <inheritdoc />
        public IReadOnlyList<FurionServiceRegistration> GetServices() => services;
    }
}
