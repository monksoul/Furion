// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Options;

namespace Furion.Tests;

/// <summary>
/// 大脑选项与原生 IOptions 管道一致性测试
/// </summary>
/// <remarks>
/// 原始选项单例与 IOptions 视图必须指向同一个实例，不能各建一份。
/// </remarks>
public sealed class FurionOptionsNativePipelineTests
{
    /// <summary>
    /// 验证大脑选项、控制器选项与模块选项只存在一个实例
    /// </summary>
    [Test]
    public async Task AddFurion_OptionsAndIOptions_ShareSameInstances()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion(static options => options.Modules.LogOrderEnabled = false);
        using var app = builder.Build();

        var brain = app.Services.GetRequiredService<FurionOptions>();
        await Assert.That(app.Services.GetRequiredService<IOptions<FurionOptions>>().Value).IsSameReferenceAs(brain);
        await Assert.That(app.Services.GetRequiredService<FurionControllerOptions>()).IsSameReferenceAs(brain.Controllers);
        await Assert.That(app.Services.GetRequiredService<IOptions<FurionControllerOptions>>().Value).IsSameReferenceAs(brain.Controllers);
        await Assert.That(app.Services.GetRequiredService<FurionModuleOptions>()).IsSameReferenceAs(brain.Modules);
        await Assert.That(app.Services.GetRequiredService<IOptions<FurionModuleOptions>>().Value).IsSameReferenceAs(brain.Modules);
        await Assert.That(app.Services.GetRequiredService<IOptions<FurionPluginHostOptions>>().Value).IsSameReferenceAs(brain.PluginHost);
    }
}
