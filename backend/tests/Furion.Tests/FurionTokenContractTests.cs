// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;

namespace Furion.Tests;

/// <summary>
/// 令牌与签发授权契约的性质测试
/// </summary>
/// <remarks>
/// 令牌对一经构造即合法，不存在先构造再校验的中间态。
/// 签发授权属于请求作用域，跨请求不可见。
/// </remarks>
public sealed class FurionTokenContractTests
{
    /// <summary>
    /// 验证令牌对无法被构造成非法态
    /// </summary>
    /// <remarks>
    /// 没有无参构造，也没有公开校验方法，属性全部只读。
    /// 空白令牌在唯一构造入口即被拒绝。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TokenPair_CannotBeConstructedInvalid(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var type = typeof(FurionTokenPair);
        await Assert.That(type.GetConstructor(Type.EmptyTypes)).IsNull().Because("FurionTokenPair must not expose a parameterless constructor that yields empty tokens.");
        await Assert.That(type.GetMethod("Validate", BindingFlags.Public | BindingFlags.Instance)).IsNull().Because("A validating constructor replaces the remember-to-call Validate contract.");

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            await Assert.That(property.GetSetMethod(nonPublic: false)).IsNull().Because($"FurionTokenPair.{property.Name} must be get-only.");
            await Assert.That(property.GetSetMethod(nonPublic: true)).IsNull().Because($"FurionTokenPair.{property.Name} must not expose an init accessor that with-expressions could use.");
        }

        await Assert.That(() => new FurionTokenPair(" ", "refresh-token", DateTimeOffset.UtcNow)).ThrowsExactly<ArgumentException>();
        await Assert.That(() => new FurionTokenPair("access-token", "  ", DateTimeOffset.UtcNow)).ThrowsExactly<ArgumentException>();

        var pair = new FurionTokenPair("access-token", "refresh-token", DateTimeOffset.UtcNow);
        var clone = pair with { };
        await Assert.That(clone).IsEqualTo(pair).Because("A with-expression may only shallow-copy; get-only members cannot be reassigned.");
    }

    /// <summary>
    /// 验证签发授权不会跨请求泄露
    /// </summary>
    /// <remarks>
    /// 授权实例按请求作用域登记，一个请求开启授权时另一个请求读到未激活。
    /// 请求作用域释放后，已捕获的实例立即失效。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Grant_NeverLeaksAcrossRequests(CancellationToken cancellationToken)
    {
        var services = new ServiceCollection();
        services.AddScoped<FurionAuthenticationGrantAccessor>();
        services.AddScoped<IFurionAuthenticationGrantAccessor>(static provider => provider.GetRequiredService<FurionAuthenticationGrantAccessor>());
        using var root = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        var firstRequest = root.CreateScope();
        var firstGrant = firstRequest.ServiceProvider.GetRequiredService<FurionAuthenticationGrantAccessor>();
        using (firstGrant.Begin())
        {
            using var secondRequest = root.CreateScope();
            var secondGrant = secondRequest.ServiceProvider.GetRequiredService<IFurionAuthenticationGrantAccessor>();

            await Assert.That(secondGrant).IsNotSameReferenceAs(firstGrant).Because("Each request must resolve its own scoped accessor instance.");
            await Assert.That(secondGrant.IsActive).IsFalse().Because("An authentication grant in one request must not leak into another request.");
            await Assert.That(await Task.Run(() => firstGrant.IsActive, cancellationToken)).IsTrue();
        }

        await Assert.That(firstGrant.IsActive).IsFalse();
        firstRequest.Dispose();
        await Assert.That(firstGrant.IsActive).IsFalse().Because("Request scope disposal must invalidate any captured accessor instance.");
    }
}
