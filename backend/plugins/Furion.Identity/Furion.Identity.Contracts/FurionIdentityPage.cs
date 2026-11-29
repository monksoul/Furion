// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity;

/// <summary>
/// 身份管理分页结果
/// </summary>
/// <remarks>
/// 页码从 1 起。
/// </remarks>
/// <typeparam name="T">当前页条目类型</typeparam>
/// <param name="Items">当前页数据</param>
/// <param name="Total">总条数</param>
/// <param name="Page">当前页码</param>
/// <param name="PageSize">每页条数</param>
public sealed record FurionIdentityPage<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);
