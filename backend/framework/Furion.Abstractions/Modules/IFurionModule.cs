// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 模块契约
/// </summary>
/// <remarks>
/// 模块可以声明依赖，依赖的模块先执行。
/// 模块必须有公共无参构造器。
/// 同一次装配里每个模块类型只创建一个实例，构建期与应用期共用。
/// </remarks>
public interface IFurionModule
{
    /// <summary>
    /// 装配服务注册
    /// </summary>
    /// <remarks>
    /// 宿主与平台模块在宿主构建前执行，插件模块在插件激活时执行。
    /// 同一服务类型后注册的覆盖先注册的。
    /// </remarks>
    /// <param name="context">模块构建期上下文</param>
    void ConfigureBuilder(FurionModuleBuilderContext context)
    {
    }

    /// <summary>
    /// 装配中间件与端点
    /// </summary>
    /// <remarks>
    /// 宿主与平台模块在宿主构建完成后、启动前执行，插件模块在插件激活时执行。
    /// </remarks>
    /// <param name="context">模块应用期上下文</param>
    void ConfigureApp(FurionModuleAppContext context)
    {
    }
}
