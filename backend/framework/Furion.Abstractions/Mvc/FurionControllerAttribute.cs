// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Mvc;

/// <summary>
/// Furion 控制器标记
/// </summary>
/// <remarks>
/// 公开、非抽象、非泛型的普通类贴上本标记就成为控制器。
/// 动词、路由与绑定源按 ASP.NET Core 约定自动补齐，显式写出的特性优先。
/// 控制器按 <see cref="Microsoft.AspNetCore.Mvc.ApiControllerAttribute" /> 语义处理。
/// </remarks>
/// <param name="name">控制器名，默认空时由类型名派生</param>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class FurionControllerAttribute(string? name = null) : Attribute
{
    /// <summary>
    /// 控制器名
    /// </summary>
    /// <remarks>
    /// 默认空，非空时覆盖控制器名，自动补齐的 [controller] 路由段取该值。
    /// </remarks>
    public string? Name { get; } = name;
}
