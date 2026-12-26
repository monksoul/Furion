// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Pipeline;

/// <summary>
/// 插件终端调用限时元数据
/// </summary>
/// <remarks>
/// 贴到控制器或动作上放宽插件调用限时，也可作端点元数据对象。
/// 插件不能关闭限时，自行声明关闭会在端点登记期被拒绝。
/// 声明的 <see cref="TimeoutSeconds" /> 非零时必须为正数且不超过统一限时的十倍，否则登记期失败。
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class FurionPluginInvocationMetadataAttribute : Attribute
{
    /// <summary>
    /// 是否禁用本次调用的限时
    /// </summary>
    /// <remarks>
    /// 为真时本次调用不受插件调用限时约束。
    /// 该开关只保留给框架自动附加的流式与长连接端点，插件自行声明会在端点登记期被拒绝。
    /// 与 <see cref="TimeoutSeconds" /> 一起设置时以本属性为准。
    /// </remarks>
    public bool DisableTimeout { get; internal init; }

    /// <summary>
    /// 本次调用的限时秒数
    /// </summary>
    /// <remarks>
    /// 0 表示未声明，按插件调用限时执行。
    /// 只对本次端点调用生效，非零时必须为正数且不超过统一限时的十倍。
    /// </remarks>
    public int TimeoutSeconds { get; init; }
}
