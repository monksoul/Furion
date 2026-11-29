// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Tests.ProviderContract;

namespace Furion.Tests.ProviderPlugin;

/// <summary>
/// 提供方插件模块
/// </summary>
/// <remarks>
/// 注册共享契约的实现，供已声明依赖的消费方插件解析。
/// </remarks>
public sealed class ProviderModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddSingleton<IProviderPing, ProviderPing>();
    }
}
