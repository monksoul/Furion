// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using Furion.Web.Responses;

namespace Furion.Tests;

/// <summary>
/// 不变量类型只读性测试
/// </summary>
/// <remarks>
/// 资源受限细节、信任拒绝细节与认证提供方都是不变量类型，属性只读，构造期校验是唯一入口。
/// </remarks>
public sealed class FurionResourceDenialTests
{
    /// <summary>
    /// 验证 with 表达式无法改出非法状态码或空字段
    /// </summary>
    [Test]
    public async Task WithExpression_CannotProduceInvalidStatusCode()
    {
        var properties = new[]
        {
            typeof(FurionResourceDenial).GetProperty(nameof(FurionResourceDenial.StatusCode)),
            typeof(FurionResourceDenial).GetProperty(nameof(FurionResourceDenial.Field)),
            typeof(FurionPackageTrustDenial).GetProperty(nameof(FurionPackageTrustDenial.PluginId)),
            typeof(FurionPackageTrustDenial).GetProperty(nameof(FurionPackageTrustDenial.Fingerprint)),
            typeof(FurionPackageTrustDenial).GetProperty(nameof(FurionPackageTrustDenial.Signer)),
            typeof(FurionAuthenticationProvider).GetProperty(nameof(FurionAuthenticationProvider.PluginId)),
            typeof(FurionAuthenticationProvider).GetProperty(nameof(FurionAuthenticationProvider.DisplayName)),
            typeof(FurionAuthenticationProvider).GetProperty(nameof(FurionAuthenticationProvider.SupportsChallenge))
        };

        foreach (var property in properties)
        {
            await Assert.That(property).IsNotNull();
            await Assert.That(property!.CanWrite).IsFalse()
                .Because($"{property.Name} must stay read-only so a with expression cannot produce an invalid value");
        }

        await Assert.That(() => FurionResourceDenial.Conflict(" ")).ThrowsExactly<ArgumentException>();
    }
}
