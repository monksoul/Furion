// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry.Events;
using Furion.Web.Authentication;

namespace Furion.Tests;

/// <summary>
/// 命名约定守卫测试
/// </summary>
/// <remarks>
/// 公开符号的命名按角色表达语义。
/// 公开特性类型以 Attribute 结尾。
/// </remarks>
public sealed class FurionNamingTests
{
    /// <summary>
    /// 验证认证域结果类型与 wire 响应类型按角色命名
    /// </summary>
    [Test]
    public async Task NameByRole()
    {
        var authentication = typeof(FurionLoginResult).Assembly.GetExportedTypes()
            .Where(static type => type.Namespace == "Furion.Web.Authentication")
            .Select(static type => type.Name)
            .ToArray();

        await Assert.That(authentication).Contains(nameof(FurionLoginResult));
        await Assert.That(authentication).Contains(nameof(FurionLoginResponse));
        await Assert.That(authentication).DoesNotContain("FurionLoginResponseBody");
    }

    /// <summary>
    /// 验证事件类型使用过去式命名
    /// </summary>
    [Test]
    public async Task EventsUsePastTense()
    {
        var residueEvent = typeof(FurionPluginUnloadResidueDiagnosedEvent);
        await Assert.That(residueEvent.Name).IsEqualTo("FurionPluginUnloadResidueDiagnosedEvent");
        await Assert.That(residueEvent.IsSubclassOf(typeof(FurionPluginEvent))).IsTrue();
    }

    /// <summary>
    /// 验证布尔成员按角色命名且配置键开关默认真
    /// </summary>
    [Test]
    public async Task BooleanMembersReadAsBooleans()
    {
        var optionTypes = new[] { typeof(FurionOptions).Assembly, typeof(FurionInstallOptions).Assembly }
            .SelectMany(static assembly => assembly.GetExportedTypes())
            .Where(static type => type.IsClass && type.Name.EndsWith("Options", StringComparison.Ordinal))
            .ToArray();

        var configurationKeySwitches = new HashSet<string>(StringComparer.Ordinal)
        {
            "Furion.FurionCacheEvictionOptions.Enabled",
            "Furion.Discovery.FurionDiscoveryOptions.Enabled",
            "Furion.Watchdog.FurionWatchdogOptions.Enabled",
            "Furion.Modules.FurionModuleOptions.LogOrder"
        };
        var bare = new List<string>();
        foreach (var type in optionTypes)
        {
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (property.PropertyType == typeof(bool)
                    && (property.Name == "Enabled" || property.Name == "LogOrder")
                    && !configurationKeySwitches.Contains($"{type.FullName}.{property.Name}"))
                {
                    bare.Add($"{type.FullName}.{property.Name}");
                }
            }
        }

        await Assert.That(bare).IsEmpty().Because(string.Join(Environment.NewLine, bare));
        await Assert.That(new FurionModuleOptions().LogOrder).IsTrue();
        await Assert.That(new FurionCacheEvictionOptions().Enabled).IsTrue();
        await Assert.That(new FurionDiscoveryOptions().Enabled).IsTrue();
        await Assert.That(new FurionWatchdogOptions().Enabled).IsTrue();
    }

    /// <summary>
    /// 验证错误码常量名与码值词根一致
    /// </summary>
    [Test]
    public async Task ErrorCodeConstantMatchesValue()
    {
        await Assert.That(FurionDefaults.PluginFurionNotRemovableCode).IsEqualTo("plugin.furion_not_removable");
        await Assert.That(typeof(FurionDefaults).GetField("PluginBrainNotRemovableCode", BindingFlags.Public | BindingFlags.Static)).IsNull();
    }

    /// <summary>
    /// 验证契约程序集的公开特性都以 Attribute 结尾
    /// </summary>
    [Test]
    public async Task PublicAttributes_AllEndWithAttributeSuffix()
    {
        var attributeTypes = typeof(FurionDefaults).Assembly.GetExportedTypes()
            .Where(static type => type.IsSubclassOf(typeof(Attribute)))
            .ToArray();
        var missingSuffix = attributeTypes
            .Where(static type => !type.Name.EndsWith("Attribute", StringComparison.Ordinal))
            .Select(static type => type.FullName ?? type.Name)
            .ToArray();

        await Assert.That(attributeTypes).IsNotEmpty();
        await Assert.That(missingSuffix).IsEmpty().Because("every public attribute type in the contracts assembly must end with the Attribute suffix");
    }
}
