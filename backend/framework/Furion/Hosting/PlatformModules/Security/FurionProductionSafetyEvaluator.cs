// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 生产安全门判定
/// </summary>
internal static class FurionProductionSafetyEvaluator
{
    /// <summary>
    /// 收集不安全项
    /// </summary>
    /// <param name="facts">安全事实</param>
    /// <param name="options">安全门选项</param>
    /// <returns>没有不安全项或允许临时密钥时为空</returns>
    /// <exception cref="ArgumentNullException">事实或选项为空时抛出</exception>
    public static IReadOnlyList<string> Collect(FurionProductionSafetyFacts facts, FurionProductionSafetyOptions options)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(options);

        if (options.AllowEphemeralKeys)
        {
            return [];
        }

        var problems = new List<string>(2);
        if (facts.ConfigurationKeysEphemeral)
        {
            problems.Add("the configuration protection key ring is not writable, so protected configuration values are encrypted with an in-process key that is lost on restart");
        }

        if (facts.ExternalLoginKeysEphemeral)
        {
            problems.Add("the external login state key ring is not writable, so every issued state parameter becomes invalid after a restart");
        }

        return problems;
    }
}
