// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 序列化异常携带稳定错误码的测试
/// </summary>
/// <remarks>
/// 检查异常自带的错误码、内部异常与消息透传。
/// 错误码是公开约定，改动会让依赖它的调用方失败。
/// </remarks>
public sealed class FurionSerializationExceptionTests
{
    /// <summary>
    /// 验证单参数构造设置稳定错误码
    /// </summary>
    [Test]
    public async Task Ctor_Message_SetsCode()
    {
        var exception = new FurionSerializationException("The value cannot be serialized.");

        await Assert.That(exception.Code).IsEqualTo("serialization.operation_failed");
        await Assert.That(exception.Message).IsEqualTo("The value cannot be serialized.");
    }

    /// <summary>
    /// 验证带内部异常构造同时设置错误码与内部异常
    /// </summary>
    [Test]
    public async Task Ctor_MessageAndInner_SetsCodeAndInner()
    {
        var inner = new NotSupportedException();

        var exception = new FurionSerializationException("The value cannot be serialized.", inner);

        await Assert.That(exception.Code).IsEqualTo("serialization.operation_failed");
        await Assert.That(exception.InnerException).IsSameReferenceAs(inner);
    }

    /// <summary>
    /// 验证序列化错误码使用点分域前缀
    /// </summary>
    /// <remarks>
    /// 错误码域与命名空间末段一致，发布后按码编程的客户端依赖这个前缀。
    /// </remarks>
    [Test]
    public async Task OperationFailedCode_UsesSerializationDomain()
    {
        var exception = new FurionSerializationException("The value cannot be serialized.");

        await Assert.That(FurionSerializationException.OperationFailedCode).IsEqualTo("serialization.operation_failed")
            .Because("the serialization error code must use the dot-separated 'serialization' domain");
        await Assert.That(exception.Code).IsEqualTo(FurionSerializationException.OperationFailedCode)
            .Because("the exception code must be the declared constant");
    }
}
