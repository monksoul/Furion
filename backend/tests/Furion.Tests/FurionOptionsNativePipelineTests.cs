// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Options;

namespace Furion.Tests;

/// <summary>
/// 大脑选项与原生 <see cref="IOptions{T}" /> 管道一致性测试
/// </summary>
/// <remarks>
/// 大脑选项单例与 <see cref="IOptions{T}" /> 视图必须指向同一个实例。
/// </remarks>
public sealed class FurionOptionsNativePipelineTests
{
    /// <summary>
    /// 验证大脑、控制器、模块与插件宿主选项各只有一个实例
    /// </summary>
    [Test]
    public async Task AddFurion_OptionsAndIOptions_ShareSameInstances()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion(static options => options.Modules.LogOrder = false);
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
