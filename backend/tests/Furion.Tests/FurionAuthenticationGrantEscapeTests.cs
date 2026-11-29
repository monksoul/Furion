// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;

namespace Furion.Tests;

/// <summary>
/// 认证调用授权逃逸测试
/// </summary>
/// <remarks>
/// 授权只属于本次认证调用，随请求作用域释放失效。
/// 同一请求内的并行分支共享同一份只读状态，取消依赖异步流复制的旧语义。
/// </remarks>
public sealed class FurionAuthenticationGrantEscapeTests
{
    /// <summary>
    /// 验证请求作用域释放后捕获的授权实例立即失效
    /// </summary>
    /// <remarks>
    /// 请求结束即释放作用域登记，即便调用方仍持有实例引用也读不到激活状态。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Grant_DoesNotSurviveScopeDispose(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        using var root = CreateProvider();
        var requestScope = root.CreateScope();
        var accessor = requestScope.ServiceProvider.GetRequiredService<FurionAuthenticationGrantAccessor>();
        var active = accessor.Begin();

        await Assert.That(accessor.IsActive).IsTrue();

        requestScope.Dispose();

        await Assert.That(accessor.IsActive).IsFalse().Because("A captured accessor must not keep minting tokens after its request scope ends.");
        active.Dispose();
        await Assert.That(accessor.IsActive).IsFalse();
    }

    /// <summary>
    /// 验证同一请求内的并行分支共享授权状态
    /// </summary>
    /// <remarks>
    /// 授权按请求作用域共享，不按异步流复制。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Grant_IsSharedWithinRequest(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        using var root = CreateProvider();
        using var requestScope = root.CreateScope();
        var accessor = requestScope.ServiceProvider.GetRequiredService<FurionAuthenticationGrantAccessor>();
        var readOnly = requestScope.ServiceProvider.GetRequiredService<IFurionAuthenticationGrantAccessor>();

        using (accessor.Begin())
        {
            await Assert.That(readOnly.IsActive).IsTrue();
            await Assert.That(readOnly).IsSameReferenceAs(accessor);
        }

        await Assert.That(readOnly.IsActive).IsFalse();
    }

    /// <summary>
    /// 验证嵌套授权释放内层后外层仍有效
    /// </summary>
    [Test]
    public async Task NestedGrant_InnerDispose_KeepsOuterActive()
    {
        using var root = CreateProvider();
        using var requestScope = root.CreateScope();
        var accessor = requestScope.ServiceProvider.GetRequiredService<FurionAuthenticationGrantAccessor>();

        using var outer = accessor.Begin();
        using (accessor.Begin())
        {
            await Assert.That(accessor.IsActive).IsTrue();
        }

        await Assert.That(accessor.IsActive).IsTrue();
    }

    /// <summary>
    /// 构造与大脑一致的请求作用域授权登记
    /// </summary>
    /// <returns>可创建请求作用域的根容器</returns>
    private static ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();
        services.AddScoped<FurionAuthenticationGrantAccessor>();
        services.AddScoped<IFurionAuthenticationGrantAccessor>(static provider => provider.GetRequiredService<FurionAuthenticationGrantAccessor>());
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }
}
