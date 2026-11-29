// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件运行时宿主的动态服务隔离
/// </summary>
internal sealed partial class FurionPluginRuntimeHost
{
    /// <summary>
    /// 隔离插件动态服务并返回旧容器
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>被隔离的自有容器，无容器时为空</returns>
    private IServiceProvider? QuarantineDynamicServices(string pluginId)
    {
        return _services.GetService<FurionDynamicServiceRegistry>() is { } dynamicServices
            ? dynamicServices.QuarantineAndCapture(pluginId)
            : null;
    }
}
