// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 判断配置键名是否算机密的测试
/// </summary>
/// <remarks>
/// 短标记词按词边界命中，无分隔小写复合词按显式长标记词命中。
/// 键盘快捷键一类无害键不得误判。
/// </remarks>
public sealed class FurionSecretConfigurationKeyTests
{
    /// <summary>
    /// 验证词边界上的无害键名不被误判为机密
    /// </summary>
    /// <param name="key">配置键全路径</param>
    [Test]
    [Arguments("Furion:Plugins:demo:keyboardShortcut")]
    [Arguments("Furion:Plugins:demo:monkey")]
    [Arguments("Furion:Plugins:demo:keynote")]
    public async Task IsSecretConfigurationKey_BoundaryWords_ReturnFalse(string key)
    {
        await Assert.That(FurionSecretKeyMatcher.IsSecret(key)).IsFalse();
    }

    /// <summary>
    /// 验证无分隔复合词各大小写写法一律判为机密
    /// </summary>
    /// <param name="key">配置键全路径</param>
    [Test]
    [Arguments("apikey")]
    [Arguments("ApiKey")]
    [Arguments("APIKEY")]
    [Arguments("Furion:Plugins:demo:apikey")]
    [Arguments("secretkey")]
    [Arguments("SecretKey")]
    [Arguments("accesskey")]
    [Arguments("AccessKey")]
    [Arguments("privatekey")]
    [Arguments("PrivateKey")]
    [Arguments("signingkey")]
    [Arguments("encryptionkey")]
    [Arguments("masterkey")]
    public async Task IsSecretConfigurationKey_CompoundKeys_ReturnTrue(string key)
    {
        await Assert.That(FurionSecretKeyMatcher.IsSecret(key)).IsTrue();
    }

    /// <summary>
    /// 验证全大写无分隔的短标记后缀判为机密
    /// </summary>
    /// <param name="key">配置键全路径</param>
    [Test]
    [Arguments("MYKEY")]
    [Arguments("REDISKEY")]
    [Arguments("MYPWD")]
    [Arguments("Furion:Plugins:demo:MYKEY")]
    [Arguments("Furion:Redis:REDISKEY")]
    [Arguments("Furion:Auth:MYPWD")]
    public async Task IsSecretConfigurationKey_UppercaseShortMarkerSuffix_ReturnTrue(string key)
    {
        await Assert.That(FurionSecretKeyMatcher.IsSecret(key)).IsTrue();
    }
}
