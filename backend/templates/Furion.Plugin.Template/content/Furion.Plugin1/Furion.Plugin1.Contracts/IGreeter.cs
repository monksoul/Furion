// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugin1.Contracts;

/// <summary>
/// 插件对外暴露的服务契约
/// </summary>
/// <remarks>
/// 契约只放接口、上下文与选项，不引用插件实现，提供者与消费方共用同一份类型。
/// </remarks>
public interface IGreeter
{
    /// <summary>
    /// 生成问候文本
    /// </summary>
    /// <param name="name">被问候者名称</param>
    /// <returns>问候文本</returns>
    string Greet(string name);
}
