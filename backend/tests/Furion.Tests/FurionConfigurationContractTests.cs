// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 运行时配置错误码公开常量的测试
/// </summary>
/// <remarks>
/// 插件按错误码判断原因，所以配置域错误码必须是公开常量。
/// 工厂方法产出的异常码必须等于对应常量。
/// </remarks>
public sealed class FurionConfigurationContractTests
{
    /// <summary>
    /// 配置域错误码常量名与期望值
    /// </summary>
    private static readonly Dictionary<string, string> s_expectedCodes = new(StringComparer.Ordinal)
    {
        ["InvalidKeyCode"] = "configuration.invalid_key",
        ["InvalidRequestCode"] = "configuration.invalid_request",
        ["UnavailableCode"] = "configuration.unavailable",
        ["ProtectedKeyCode"] = "configuration.protected_key"
    };

    /// <summary>
    /// 验证配置域错误码以公开常量声明
    /// </summary>
    [Test]
    public async Task ConfigurationExceptionCodes_ArePublicConstants()
    {
        var constants = typeof(FurionConfigurationException)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && !field.IsInitOnly && field.FieldType == typeof(string))
            .ToDictionary(field => field.Name, field => (string)field.GetRawConstantValue()!, StringComparer.Ordinal);

        foreach (var expected in s_expectedCodes)
        {
            await Assert.That(constants.ContainsKey(expected.Key)).IsTrue()
                .Because($"configuration error code {expected.Key} must be a public constant so plugins can reference it");
            await Assert.That(constants[expected.Key]).IsEqualTo(expected.Value)
                .Because($"configuration error code {expected.Key} must keep its frozen value");
        }
    }

    /// <summary>
    /// 验证配置工厂方法使用公开常量
    /// </summary>
    [Test]
    public async Task ConfigurationFactories_UsePublicConstants()
    {
        await Assert.That(FurionConfigurationException.InvalidKey("Invalid configuration key.").Code)
            .IsEqualTo("configuration.invalid_key");
        await Assert.That(FurionConfigurationException.InvalidRequest("Invalid configuration request.").Code)
            .IsEqualTo("configuration.invalid_request");
        await Assert.That(FurionConfigurationException.Unavailable("Configuration is unavailable.").Code)
            .IsEqualTo("configuration.unavailable");
        await Assert.That(FurionConfigurationException.ProtectedKey("Protected configuration key.").Code)
            .IsEqualTo("configuration.protected_key");
    }
}
