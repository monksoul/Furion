// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc;

namespace Furion.Tests.OpenApiPlugin;

/// <summary>
/// 声明式端点处理器
/// </summary>
/// <remarks>
/// 处理器带 <c>[Obsolete]</c> 标注，只在文档扫描用例里使用。
/// </remarks>
public static class OpenApiDeclaredHandlers
{
    /// <summary>
    /// 回显路由与请求体
    /// </summary>
    /// <param name="id">路由标识</param>
    /// <param name="payload">请求体载荷</param>
    /// <returns>拼接结果</returns>
    [Obsolete("declared probe endpoint")]
    public static string Echo([FromRoute] string id, [FromBody] DeclaredPayload payload) => id + ":" + payload.Value;
}

/// <summary>
/// 声明式端点载荷
/// </summary>
/// <remarks>
/// 只作为 <c>Echo</c> 的请求体，其形状出现在文档里。
/// </remarks>
/// <param name="Value">载荷值</param>
public sealed record DeclaredPayload(string Value);
