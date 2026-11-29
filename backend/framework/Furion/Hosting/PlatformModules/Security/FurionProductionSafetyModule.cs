// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Options;

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 登记生产安全门所需的服务
/// </summary>
/// <remarks>
/// 只登记服务，不改变任何宿主默认值。
/// 安全门托管服务先于插件启动宿主登记，非开发环境在插件激活前拒绝启动。
/// </remarks>
[FurionModule(After = [typeof(FurionCoreServicesModule)], Before = [typeof(FurionStartupModule)])]
internal sealed class FurionProductionSafetyModule : IFurionModule
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var services = context.Services;
        services.AddSingleton(new FurionProductionSafetyFacts());
        services.AddOptions<FurionProductionSafetyOptions>().Bind(context.Configuration.GetSection(FurionProductionSafetyOptions.ConfigurationSectionName));
        services.AddSingleton(static serviceProvider => serviceProvider.GetRequiredService<IOptions<FurionProductionSafetyOptions>>().Value);
        services.AddHostedService<FurionProductionSafetyHost>();
    }
}
