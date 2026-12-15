// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace Furion.Hosting.Mvc;

/// <summary>
/// 识别贴了插件控制器标记的控制器
/// </summary>
/// <remarks>
/// 公开、非抽象、非泛型的类贴 <see cref="FurionControllerAttribute" /> 时识别为控制器。
/// 贴 <see cref="NonControllerAttribute" /> 的类不识别。
/// 其余类沿用原生 <see cref="ControllerFeatureProvider" /> 的规则。
/// </remarks>
internal sealed class FurionControllerFeatureProvider : ControllerFeatureProvider
{
    /// <summary>
    /// 判断类型是否为控制器
    /// </summary>
    /// <param name="typeInfo">待判定类型</param>
    /// <returns>类型是控制器时返回真</returns>
    internal bool IsControllerType(TypeInfo typeInfo) => IsController(typeInfo);

    /// <inheritdoc />
    protected override bool IsController(TypeInfo typeInfo)
    {
        if (base.IsController(typeInfo))
        {
            return true;
        }

        return typeInfo.IsDefined(typeof(FurionControllerAttribute), inherit: true)
               && !typeInfo.IsDefined(typeof(NonControllerAttribute), inherit: true)
               && typeInfo is { IsClass: true, IsPublic: true, IsAbstract: false, ContainsGenericParameters: false };
    }
}
