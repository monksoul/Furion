// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Routing;

namespace Furion.Modules;

/// <summary>
/// 模块装配管道契约
/// </summary>
/// <remarks>
/// 原生中间件与端点的写法保持不变。
/// 宿主与平台模块拿到宿主原生管道，插件模块拿到绑定插件标识的受控管道。
/// 插件中间件与端点默认归入插件公开前缀并接受守卫，根前端槽除外。
/// </remarks>
public interface IFurionModulePipeline : IApplicationBuilder, IEndpointRouteBuilder;
