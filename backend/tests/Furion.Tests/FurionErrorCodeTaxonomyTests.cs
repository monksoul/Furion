// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 契约错误码的类域测试
/// </summary>
/// <remarks>
/// 契约内声明的错误码常量必须落在所在异常类型的类域内。
/// 新增异常类型或错误码常量时，必须在这里登记类域，漏登记即失败。
/// </remarks>
public sealed class FurionErrorCodeTaxonomyTests
{
    /// <summary>
    /// 异常类型全名到允许的错误码前缀
    /// </summary>
    private static readonly Dictionary<string, string[]> s_domains = new(StringComparer.Ordinal)
    {
        ["Furion.Configuration.FurionConfigurationException"] = ["configuration."],
        ["Furion.Events.FurionEventException"] = ["event."],
        ["Furion.Modules.FurionModuleException"] = ["module."],
        ["Furion.Plugins.Dependency.FurionPluginDependencyException"] = ["plugin.dependency."],
        ["Furion.Plugins.Manifest.FurionPluginEndpointException"] = ["endpoint."],
        ["Furion.Plugins.Manifest.FurionPluginVersionException"] = ["plugin."],
        ["Furion.Plugins.Packaging.FurionPluginPackageException"] = ["plugin.package."],
        ["Furion.Plugins.Registry.FurionPluginAlreadyInstalledException"] = ["plugin."],
        ["Furion.Plugins.Registry.FurionPluginNotFoundException"] = ["plugin."],
        ["Furion.Serialization.FurionSerializationException"] = ["serialization."],
        ["Furion.Tenancy.FurionTenantException"] = ["tenant."],
        ["Furion.Web.PluginCall.FurionPluginCallException"] = ["plugin_call."]
    };

    /// <summary>
    /// 验证每个常量错误码都落在声明类型的类域内
    /// </summary>
    [Test]
    public async Task Codes_MatchDeclaringTypeDomain()
    {
        var violations = new List<string>();
        var registered = 0;
        foreach (var exceptionType in ContractExceptionTypes())
        {
            var codes = CodeConstants(exceptionType);
            if (codes.Count == 0)
            {
                continue;
            }

            var fullName = exceptionType.FullName ?? exceptionType.Name;
            if (!s_domains.TryGetValue(fullName, out var prefixes))
            {
                violations.Add(fullName + " is not registered with a class domain");
                continue;
            }

            registered++;
            foreach (var (name, value) in codes)
            {
                if (!prefixes.Any(prefix => value.StartsWith(prefix, StringComparison.Ordinal)))
                {
                    violations.Add($"{fullName}.{name} = {value} is outside [{string.Join(", ", prefixes)}]");
                }
            }
        }

        await Assert.That(violations).IsEmpty()
            .Because("every constant error code must stay inside the domain of its declaring exception type");
        await Assert.That(registered).IsEqualTo(s_domains.Count)
            .Because("the registered domain table must match the contract exception types that declare code constants");
    }

    /// <summary>
    /// 验证签名校验失败报告包域错误码
    /// </summary>
    [Test]
    public async Task SignatureFailure_ReportsPackageDomainCode()
    {
        var exception = FurionPluginPackageException.SignatureInvalid("demo", "digest mismatch");

        await Assert.That(exception.Code).IsEqualTo("plugin.package.signature_invalid")
            .Because("a signature failure is a package-domain failure.");
    }

    /// <summary>
    /// 验证租户归属失败使用独立错误码
    /// </summary>
    [Test]
    public async Task TenantAttributionFailure_UsesDedicatedCode()
    {
        var exception = FurionEventException.TenantDenied("tenant-a", "tenant-b");

        await Assert.That(exception.Code).IsEqualTo("event.tenant_attribution_denied")
            .Because("a tenant attribution failure must not reuse the plugin attribution code.");
    }

    /// <summary>
    /// 收集契约程序集里带常量错误码的公开异常类型
    /// </summary>
    /// <returns>按全名排序的异常类型</returns>
    private static IEnumerable<Type> ContractExceptionTypes() =>
        new[] { typeof(FurionException).Assembly, Assembly.Load("Furion.Hosting") }
            .SelectMany(static assembly => assembly.GetExportedTypes())
            .Where(static type => type.IsClass && !type.IsAbstract && typeof(FurionException).IsAssignableFrom(type))
            .OrderBy(static type => type.FullName, StringComparer.Ordinal);

    /// <summary>
    /// 读出异常类型上以 <c>Code</c> 结尾的公开字符串常量
    /// </summary>
    /// <param name="exceptionType">异常类型</param>
    /// <returns>常量名与取值</returns>
    private static List<(string Name, string Value)> CodeConstants(Type exceptionType) =>
    [
        .. exceptionType.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(static field => field.IsLiteral && field.FieldType == typeof(string) && field.Name.EndsWith("Code", StringComparison.Ordinal))
            .Select(static field => (Name: field.Name, Value: (string)field.GetRawConstantValue()!))
            .OrderBy(static pair => pair.Name, StringComparer.Ordinal)
    ];
}
