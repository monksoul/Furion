// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 选项形态、单位与分组 setter 的一致性测试
/// </summary>
/// <remarks>
/// 分组 setter 拒绝空值，时长属性统一为 TimeSpan。
/// 兄弟选项统一为 record 形态。
/// </remarks>
public sealed class FurionOptionsShapeTests
{
    /// <summary>
    /// 验证分组 setter 对空值抛出参数空异常
    /// </summary>
    [Test]
    public async Task GroupSetters_ThrowOnNull()
    {
        var assignments = new (string Name, Action<FurionOptions> Assign)[]
        {
            ("PluginHost", static options => options.PluginHost = null!),
            ("CacheEviction", static options => options.CacheEviction = null!),
            ("RequestSecurity", static options => options.RequestSecurity = null!),
            ("PluginCall", static options => options.PluginCall = null!),
            ("Observability", static options => options.Observability = null!),
            ("Controllers", static options => options.Controllers = null!),
            ("Modules", static options => options.Modules = null!)
        };

        foreach (var assignment in assignments)
        {
            await Assert.That(() => assignment.Assign(new FurionOptions())).ThrowsExactly<ArgumentNullException>()
                .Because($"setter {assignment.Name} must reject null like its siblings.");
        }
    }

    /// <summary>
    /// 验证时长属性统一为 TimeSpan 且无 Seconds 命名
    /// </summary>
    [Test]
    public async Task DurationProperties_AllUseTimeSpan()
    {
        var optionTypes = new[] { typeof(FurionOptions).Assembly, typeof(FurionInstallOptions).Assembly }
            .SelectMany(static assembly => assembly.GetExportedTypes())
            .Where(static type => type.IsClass && type.Name.EndsWith("Options", StringComparison.Ordinal))
            .ToArray();

        var violations = new List<string>();
        foreach (var type in optionTypes)
        {
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (property.Name.EndsWith("Seconds", StringComparison.Ordinal) ||
                    (property.Name.Contains("Timeout", StringComparison.Ordinal) && property.PropertyType != typeof(TimeSpan)))
                {
                    violations.Add($"{type.FullName}.{property.Name} -> {property.PropertyType.Name}");
                }
            }
        }

        await Assert.That(violations).IsEmpty().Because(string.Join(Environment.NewLine, violations));
        await Assert.That(typeof(FurionRequestSecurityOptions).GetProperty("SignatureReplayWindow")!.PropertyType).IsEqualTo(typeof(TimeSpan));
    }

    /// <summary>
    /// 验证四个兄弟选项统一为 record 形态
    /// </summary>
    [Test]
    public async Task SiblingOptionsShareTypeShape()
    {
        foreach (var type in new[] { typeof(FurionInstallOptions), typeof(FurionDisableOptions), typeof(FurionReloadOptions), typeof(FurionUninstallOptions) })
        {
            var equalityContract = type.GetProperty("EqualityContract", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            await Assert.That(equalityContract).IsNotNull().Because($"{type.Name} must be a record so with-copy and value equality are available.");
        }
    }
}

/// <summary>
/// 缓存驱逐选项的引用稳定性测试
/// </summary>
/// <remarks>
/// DisabledRules 读取必须返回同一引用，替换后才改变。
/// </remarks>
public sealed class FurionCacheEvictionOptionsTests
{
    /// <summary>
    /// 验证选项快照保留禁用规则与稳定只读视图
    /// </summary>
    [Test]
    public async Task Snapshot_PreservesDisabledRules()
    {
        var options = new FurionCacheEvictionOptions
        {
            DisabledRules = ["metrics"],
            StaticSweepTargets = ["Example.Cache, Example"]
        };

        var snapshot = options.Snapshot();

        await Assert.That(snapshot.DisabledRules).IsEquivalentTo(["metrics"], CollectionOrdering.Matching);
        await Assert.That(ReferenceEquals(snapshot.DisabledRules, snapshot.DisabledRules)).IsTrue();
        await Assert.That(snapshot.StaticSweepTargets).IsEquivalentTo(["Example.Cache, Example"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证禁用规则读取返回同一引用
    /// </summary>
    [Test]
    public async Task DisabledRules_GetterDoesNotAllocate()
    {
        var options = new FurionCacheEvictionOptions { DisabledRules = ["metrics"] };
        var first = options.DisabledRules;
        var second = options.DisabledRules;

        await Assert.That(ReferenceEquals(first, second)).IsTrue();
        await Assert.That(first).IsEquivalentTo(["metrics"], CollectionOrdering.Matching);

        options.DisabledRules = ["json"];
        var replaced = options.DisabledRules;
        await Assert.That(ReferenceEquals(replaced, first)).IsFalse();
        await Assert.That(replaced).IsEquivalentTo(["json"], CollectionOrdering.Matching);
    }
}
