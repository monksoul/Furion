// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests.RouteAmbiguityA;

/// <summary>
/// 路由歧义测试的同名类型甲
/// </summary>
/// <remarks>
/// 与 RouteAmbiguityB 命名空间下的同名类型构成歧义。
/// 测试用同名类型，验证同名类型无法按名称解析。
/// </remarks>
public static class DuplicateRouteType;
