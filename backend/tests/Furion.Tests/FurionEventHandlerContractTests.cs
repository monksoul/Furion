// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 事件处理器契约形状测试
/// </summary>
/// <remarks>
/// 处理器拿到的上下文只读，负载只能在构造时赋值。
/// </remarks>
public sealed class FurionEventHandlerContractTests
{
    /// <summary>
    /// 验证处理器入参是上下文且只暴露只读负载
    /// </summary>
    [Test]
    public async Task HandlerContract_TakesContextWithPayload()
    {
        var method = typeof(IFurionEventHandler<>).GetMethod(nameof(IFurionEventHandler<object>.HandleAsync))!;
        var parameter = method.GetParameters()[0];

        await Assert.That(parameter.ParameterType.IsGenericType).IsTrue();
        await Assert.That(parameter.ParameterType.GetGenericTypeDefinition()).IsEqualTo(typeof(FurionEventHandlerContext<>));

        var payload = typeof(FurionEventHandlerContext<>).GetProperty(nameof(FurionEventHandlerContext<object>.Payload))!;
        await Assert.That(payload.CanRead).IsTrue();
        await Assert.That(payload.SetMethod).IsNotNull();
        await Assert.That(payload.SetMethod!.ReturnParameter.GetRequiredCustomModifiers()
            .Any(static modifier => modifier.Name == "IsExternalInit")).IsTrue()
            .Because("Payload is init-only, so handlers cannot replace the payload they were given.");
    }
}
