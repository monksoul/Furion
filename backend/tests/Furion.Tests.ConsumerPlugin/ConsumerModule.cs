// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Tests.ProviderContract;

namespace Furion.Tests.ConsumerPlugin;

/// <summary>
/// 消费方插件模块
/// </summary>
/// <remarks>
/// 端点参数直接注入共享契约，由大脑从提供方插件的注册里解析。
/// </remarks>
public sealed class ConsumerModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.MapGet("ping", (IProviderPing ping) => ping.Ping());
    }
}
