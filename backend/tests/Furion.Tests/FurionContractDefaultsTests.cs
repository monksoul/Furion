// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BindingFlags = System.Reflection.BindingFlags;
using Furion.DependencyInjection;
using Furion.Plugins.Registry;
using Furion.Web.Authentication;

namespace Furion.Tests;

/// <summary>
/// 公开契约默认实现测试
/// </summary>
/// <remarks>
/// 可选能力不得用抛异常默认实现表达。
/// 插件上下文、事件总线与生命周期管理面的关键成员必须是必实现成员。
/// </remarks>
public sealed class FurionContractDefaultsTests
{
    /// <summary>
    /// 验证插件上下文的关键面没有默认实现
    /// </summary>
    /// <remarks>
    /// 关键能力必须是必实现成员。
    /// 上下文也不得暴露强程序集句柄。
    /// </remarks>
    [Test]
    public async Task PluginContext_OptionalSurfaces_AreAbstract()
    {
        await Assert.That(typeof(IFurionPluginContext).GetProperty(nameof(IFurionPluginContext.EventBus))!.GetMethod!.IsAbstract).IsTrue();
        await Assert.That(typeof(IFurionPluginContext).GetProperty(nameof(IFurionPluginContext.Resources))!.GetMethod!.IsAbstract).IsTrue();
        await Assert.That(typeof(IFurionPluginContext).GetMethods().Any(static method => method.ReturnType == typeof(Assembly))).IsFalse();
    }

    /// <summary>
    /// 验证事件总线的全部成员没有默认实现
    /// </summary>
    [Test]
    public async Task EventBus_AllMembers_AreAbstract()
        => await Assert.That(typeof(IFurionEventBus).GetMethods()).All(method => method.IsAbstract);

    /// <summary>
    /// 验证批量令牌吊销没有默认实现
    /// </summary>
    /// <remarks>
    /// 「清单内用户一次吊销」是契约承诺，不能靠默认实现逐个用户转调来假装满足。
    /// 实现者必须显式给出真正的批量路径。
    /// </remarks>
    [Test]
    public async Task TokenRevoker_BatchRevoke_IsAbstract()
        => await Assert.That(typeof(IFurionTokenRevoker).GetMethod(nameof(IFurionTokenRevoker.RevokeManyAsync))!.IsAbstract).IsTrue();

    /// <summary>
    /// 验证公开契约的 <see cref="ValueTask{TResult}" /> 例外只有登记的三处
    /// </summary>
    /// <remarks>
    /// 公开契约默认返回 <see cref="Task" />。
    /// 三个公开成员返回 <see cref="ValueTask{TResult}" />。
    /// 新增这类成员必须同批更新例外口径与契约注释。
    /// </remarks>
    [Test]
    public async Task PublicContracts_ValueTaskSurface_IsOnlyDocumentedException()
    {
        var valueTaskMembers = new[] { typeof(FurionDefaults).Assembly, Assembly.Load("Furion.Hosting") }
            .SelectMany(static assembly => assembly.GetExportedTypes())
            .Where(static type => type.IsInterface)
            .SelectMany(static type => type.GetMethods())
            .Where(static method => method.ReturnType.IsGenericType
                && method.ReturnType.GetGenericTypeDefinition() == typeof(ValueTask<>))
            .Select(static method => $"{method.DeclaringType!.FullName}.{method.Name}")
            .Order(StringComparer.Ordinal)
            .ToArray();

        await Assert.That(valueTaskMembers).IsEquivalentTo(
        [
            "Furion.Discovery.IFurionDiscoveryStore.QueryAsync",
            "Furion.Discovery.IFurionDiscoveryStore.SummarizeAsync",
            "Furion.Tenancy.IFurionTenantResolver.ResolveAsync"
        ], CollectionOrdering.Matching)
            .Because($"ValueTask is a documented exception; only QueryAsync, SummarizeAsync and ResolveAsync may use it, but found: {string.Join(", ", valueTaskMembers)}");
    }

    /// <summary>
    /// 验证生命周期管理面的写操作与前缀查询没有默认实现
    /// </summary>
    /// <param name="name">成员名</param>
    [Test]
    [Arguments(nameof(IFurionPluginQuery.GetPublicPrefix))]
    [Arguments(nameof(IFurionPluginQuery.GetFrontendPrefix))]
    [Arguments(nameof(IFurionPluginLifecycleOperations.UpgradeAsync))]
    [Arguments(nameof(IFurionPluginLifecycleOperations.ReloadAsync))]
    [Arguments(nameof(IFurionPluginLifecycleOperations.ProvisionLicenseAsync))]
    public async Task LifecycleAdministration_WriteAndPrefix_AreAbstract(string name)
        => await Assert.That(FindLifecycleMethod(name).IsAbstract).IsTrue();

    /// <summary>
    /// 在拆分后的查询面与操作面查找生命周期成员
    /// </summary>
    /// <param name="name">成员名</param>
    /// <returns>成员信息</returns>
    private static MethodInfo FindLifecycleMethod(string name) =>
        typeof(IFurionPluginQuery).GetMethod(name) ?? typeof(IFurionPluginLifecycleOperations).GetMethod(name)
        ?? throw new InvalidOperationException($"Lifecycle member '{name}' was not found on the split contracts.");

    /// <summary>
    /// 验证待清理放弃清单没有默认实现
    /// </summary>
    [Test]
    public async Task LifecycleAdministration_AbandonedCleanups_IsAbstract()
        => await Assert.That(typeof(IFurionPluginQuery).GetProperty(nameof(IFurionPluginQuery.AbandonedCleanups))!.GetMethod!.IsAbstract).IsTrue();

    /// <summary>
    /// 验证可调上限不是编译期常量
    /// </summary>
    /// <remarks>
    /// 这些取值必须在宿主升级后立即生效。
    /// 写成 <c>const</c> 会被内联进已编译的插件，宿主调大上限对旧插件无效。
    /// </remarks>
    [Test]
    public async Task AdjustableLimits_AreNotCompileTimeConstants()
    {
        string[] adjustable =
        [
            nameof(FurionDefaults.DefaultMaxPackageSizeBytes),
            nameof(FurionDefaults.MaxManifestExtensionEntries),
            nameof(FurionDefaults.MaxManifestExtensionValueBytes),
            nameof(FurionDefaults.MaxManifestExtensionsTotalBytes),
            nameof(FurionDefaults.MaxConfigurationKeyLength),
            nameof(FurionDefaults.DiscoveryPerPluginRecordLimit),
            nameof(FurionDefaults.DiscoveryGlobalRecordLimit),
            nameof(FurionDefaults.DiscoveryQueryResultLimit),
            nameof(FurionDefaults.WatchdogPerPluginRecordLimit),
            nameof(FurionDefaults.WatchdogGlobalRecordLimit),
            nameof(FurionDefaults.WatchdogQueryResultLimit),
            nameof(FurionDefaults.WatchdogActiveGuardLimit),
            nameof(FurionDefaults.MaxSignedBodyBytes),
            nameof(FurionDefaults.PluginCallReplayWindowSeconds),
            nameof(FurionDefaults.PluginCallNonceBytes),
            nameof(FurionDefaults.PluginCallKeyBytes),
            nameof(FurionDefaults.MaxPluginCallDepth)
        ];

        var fields = typeof(FurionDefaults)
            .GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .ToDictionary(static field => field.Name, StringComparer.Ordinal);

        foreach (var name in adjustable)
        {
            await Assert.That(fields.ContainsKey(name)).IsTrue().Because($"{name} must exist on FurionDefaults.");
            var field = fields[name];
            await Assert.That(field.IsLiteral).IsFalse().Because($"{name} must not be a compile-time constant; a host-side limit change would never reach already compiled plugins.");
            await Assert.That(field.IsInitOnly).IsTrue().Because($"{name} must be static readonly.");
        }
    }

    /// <summary>
    /// 验证按消费方隔离的注册说明是实现细节
    /// </summary>
    /// <remarks>
    /// 插件作者只用 <c>AddPerConsumer</c> 与 <see cref="FurionConsumerContext" />。
    /// 注册说明不得出现在公开契约里。
    /// </remarks>
    [Test]
    public async Task PerConsumerRegistration_IsInternalImplementationDetail()
    {
        var type = typeof(FurionConsumerContext).Assembly.GetType("Furion.DependencyInjection.FurionPerConsumerRegistration");

        await Assert.That(type).IsNotNull();
        await Assert.That(type!.IsPublic).IsFalse().Because("FurionPerConsumerRegistration must stay internal; plugin authors use AddPerConsumer and FurionConsumerContext.");
    }
}
