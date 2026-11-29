// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests.ProviderContract;

/// <summary>
/// 提供方与消费方共享的契约
/// </summary>
/// <remarks>
/// 契约程序集由提供方插件随包携带，消费方只引用不复制。
/// </remarks>
public interface IProviderPing
{
    /// <summary>
    /// 返回提供方的固定标记
    /// </summary>
    /// <returns>固定标记</returns>
    string Ping();
}
