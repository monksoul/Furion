// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Furion.Plugins.Scope;
using Furion.Sandbox.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Furion.Sandbox;

/// <summary>
/// 管理控制台插件模块
/// </summary>
/// <remarks>
/// 登记管理操作审计存储，数据写入插件数据目录。
/// </remarks>
public sealed class FurionSandboxModule : IFurionModule
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">模块构建上下文为空时抛出</exception>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Services.TryAddSingleton(provider => new FurionSandboxAuditStore(
            provider.GetRequiredService<IFurionPluginEnvironment>().DataPath));
    }
}
