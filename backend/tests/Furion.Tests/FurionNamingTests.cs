// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry.Events;
using Furion.Web.Authentication;

namespace Furion.Tests;

/// <summary>
/// 命名族守卫测试
/// </summary>
/// <remarks>
/// 公开符号的命名按角色表达语义，旧名回归即失败。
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
    /// 验证布尔成员读起来像布尔值
    /// </summary>
    [Test]
    public async Task BooleanMembersReadAsBooleans()
    {
        var optionTypes = new[] { typeof(FurionOptions).Assembly, typeof(FurionInstallOptions).Assembly }
            .SelectMany(static assembly => assembly.GetExportedTypes())
            .Where(static type => type.IsClass && type.Name.EndsWith("Options", StringComparison.Ordinal))
            .ToArray();

        var bare = new List<string>();
        foreach (var type in optionTypes)
        {
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (property.PropertyType == typeof(bool) && (property.Name == "Enabled" || property.Name == "LogOrder"))
                {
                    bare.Add($"{type.FullName}.{property.Name}");
                }
            }
        }

        await Assert.That(bare).IsEmpty().Because(string.Join(Environment.NewLine, bare));
        await Assert.That(new FurionModuleOptions().LogOrderEnabled).IsTrue();
        await Assert.That(new FurionCacheEvictionOptions().CacheEvictionEnabled).IsTrue();
        await Assert.That(new FurionDiscoveryOptions().DiscoveryEnabled).IsTrue();
        await Assert.That(new FurionWatchdogOptions().WatchdogEnabled).IsTrue();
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
}
