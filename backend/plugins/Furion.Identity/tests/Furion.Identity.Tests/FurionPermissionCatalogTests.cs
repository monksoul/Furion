// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Controllers;
using Furion.Identity.Security;
using Furion.Plugins.Registry;
using Furion.Plugins.Scanning;
using Furion.Web.Authentication;
using System.Reflection;
using System.Text.Json;

namespace Furion.Identity.Tests;

/// <summary>
/// 权限目录自动发现的测试
/// </summary>
/// <remarks>
/// 目录内容来自大脑扫描面下发的权限声明，本插件不接触别的插件的程序集。
/// 插件与声明不变时复用同一目录实例。
/// </remarks>
[NotInParallel]
public sealed class FurionPermissionCatalogTests
{
    /// <summary>
    /// 身份插件标识
    /// </summary>
    private const string IdentityPluginId = "furion-identity";

    /// <summary>
    /// 样例权限声明类型
    /// </summary>
    /// <remarks>
    /// 本身没有成员，只提供一条权限声明。
    /// </remarks>
    [FurionPermission("sample.view", "Sample View")]
    private sealed class SampleAttributedType;

    /// <summary>
    /// 假插件扫描面，返回样例权限声明
    /// </summary>
    /// <remarks>
    /// 每个已激活插件都回一条样例声明，数据形状与大脑下发的载荷一致。
    /// </remarks>
    /// <param name="plugins">已激活插件信息</param>
    private sealed class SampleScanner(params FurionActivePluginSnapshot[] plugins) : IFurionPluginTypeScanner
    {
        /// <inheritdoc />
        public IReadOnlyList<FurionActivePluginSnapshot> GetActivePluginAssemblies() => plugins;

        /// <inheritdoc />
        public IReadOnlyList<string> ScanTypes(FurionPluginTypeScanRequest request) => [];

        /// <inheritdoc />
        public IReadOnlyList<FurionPluginAttributedType> ScanAttributedTypes(FurionPluginAttributeScanRequest request) =>
        [
            .. plugins.Select(static plugin => new FurionPluginAttributedType(
                plugin.PluginId,
                typeof(SampleAttributedType).FullName!,
                typeof(FurionPermissionAttribute).FullName!,
                """{"displayName":"Sample View","permission":"sample.view"}"""))
        ];
    }

    /// <summary>
    /// 假插件扫描面，回放入口程序集权限声明
    /// </summary>
    /// <remarks>
    /// 扫描数据由测试从身份插件入口程序集反射得到，模拟大脑下发的形状。
    /// </remarks>
    /// <param name="plugins">已激活插件信息</param>
    private sealed class EntryAssemblyScanner(params FurionActivePluginSnapshot[] plugins) : IFurionPluginTypeScanner
    {
        /// <summary>
        /// 特性扫描调用次数
        /// </summary>
        public int ScanCalls { get; private set; }

        /// <inheritdoc />
        public IReadOnlyList<FurionActivePluginSnapshot> GetActivePluginAssemblies() => plugins;

        /// <inheritdoc />
        public IReadOnlyList<string> ScanTypes(FurionPluginTypeScanRequest request) => [];

        /// <inheritdoc />
        public IReadOnlyList<FurionPluginAttributedType> ScanAttributedTypes(FurionPluginAttributeScanRequest request)
        {
            ScanCalls++;
            return ScanEntryAssembly(request.PluginId);
        }
    }

    /// <summary>
    /// 用测试工程程序集构造一个已激活插件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>已激活插件信息</returns>
    private static FurionActivePluginSnapshot InfoFor(string pluginId) => new(pluginId, "1.0.0", "Furion.Identity.Tests");

    /// <summary>
    /// 验证权限短码拼上插件标识
    /// </summary>
    [Test]
    public async Task Build_PrefixesPermissionWithPluginId()
    {
        var catalog = FurionPermissionCatalog.Build(new SampleScanner(InfoFor("acme")));
        var entry = (await Assert.That(catalog).HasSingleItem(item => item.Permission == "acme.sample.view"))!;
        await Assert.That(entry.DisplayName).IsEqualTo("Sample View");
    }

    /// <summary>
    /// 验证签名不变时复用同一缓存实例
    /// </summary>
    [Test]
    public async Task Build_SameSignatureReturnsCachedInstance()
    {
        var first = FurionPermissionCatalog.Build(new SampleScanner(InfoFor("cache-test")));
        var second = FurionPermissionCatalog.Build(new SampleScanner(InfoFor("cache-test")));
        await Assert.That(second).IsSameReferenceAs(first);
    }

    /// <summary>
    /// 验证激活插件集合变化时重建目录
    /// </summary>
    [Test]
    public async Task Build_ChangedPluginSetRebuildsCatalog()
    {
        var withPlugin = FurionPermissionCatalog.Build(new SampleScanner(InfoFor("rebuild-test")));
        var empty = FurionPermissionCatalog.Build(new SampleScanner());
        await Assert.That(empty).IsNotSameReferenceAs(withPlugin);
        await Assert.That(empty).IsEmpty();
    }

    /// <summary>
    /// 验证目录由大脑扫描结果生成且不用程序集句柄
    /// </summary>
    /// <remarks>
    /// 扫描面只给标识、版本、程序集简名与特性数据。
    /// 目录必须仅凭扫描数据得到与入口程序集一致的权限。
    /// </remarks>
    [Test]
    public async Task Build_ReceivesPermissionsFromKernelScanner_WithoutAssemblyHandle()
    {
        FurionPermissionCatalog.Clear();
        try
        {
            var scanner = new EntryAssemblyScanner(new FurionActivePluginSnapshot(IdentityPluginId, typeof(FurionPermissionCatalogTests).Assembly.GetName().Version!.ToString(), "Furion.Identity"));
            var catalog = FurionPermissionCatalog.Build(scanner);

            await Assert.That(catalog).IsNotEmpty();
            var expected = ReadEntryAssemblyPermissions();
            await Assert.That(catalog.Select(static entry => entry.Permission).OrderBy(static item => item, StringComparer.Ordinal).ToArray())
                .IsEquivalentTo(expected.OrderBy(static item => item, StringComparer.Ordinal).ToArray(), CollectionOrdering.Matching);
            await Assert.That(scanner.ScanCalls).IsEqualTo(1);

            var rolesView = (await Assert.That(catalog).HasSingleItem(entry => entry.Permission == "furion-identity.roles.view"))!;
            await Assert.That(rolesView.DisplayName).IsEqualTo("View roles");
            await Assert.That(rolesView.Group).IsEqualTo("roles");
            await Assert.That(catalog.Any(static entry => entry.Permission == "furion-identity.roles.manage")).IsTrue();
            await Assert.That(catalog.Any(static entry => entry.Permission == "furion-identity.users.manage")).IsTrue();
        }
        finally
        {
            FurionPermissionCatalog.Clear();
        }
    }

    /// <summary>
    /// 读取身份插件入口程序集声明的完整权限标识
    /// </summary>
    /// <returns>完整权限标识集合</returns>
    private static HashSet<string> ReadEntryAssemblyPermissions()
    {
        var permissions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (_, attribute) in ReadEntryAssemblyAttributes())
        {
            permissions.Add(IdentityPluginId + "." + attribute.Permission);
        }

        return permissions;
    }

    /// <summary>
    /// 按扫描面形状读取入口程序集权限声明
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <returns>权限声明发现结果</returns>
    private static IReadOnlyList<FurionPluginAttributedType> ScanEntryAssembly(string pluginId) =>
        [.. ReadEntryAssemblyAttributes().Select(item => CreateAttributedType(pluginId, item.TypeName, item.Attribute))];

    /// <summary>
    /// 读取入口程序集里的权限声明特性
    /// </summary>
    /// <returns>声明类型全名与权限声明特性的组合清单</returns>
    private static IReadOnlyList<(string TypeName, FurionPermissionAttribute Attribute)> ReadEntryAssemblyAttributes()
    {
        var attributes = new List<(string TypeName, FurionPermissionAttribute Attribute)>();
        foreach (var type in typeof(RolesController).Assembly.GetTypes())
        {
            if (type.IsAbstract)
            {
                continue;
            }

            var typeName = type.FullName ?? type.Name;
            attributes.AddRange(type.GetCustomAttributes<FurionPermissionAttribute>(inherit: false).Select(attribute => (typeName, attribute)));
            foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                attributes.AddRange(method.GetCustomAttributes<FurionPermissionAttribute>(inherit: false).Select(attribute => (typeName, attribute)));
            }
        }

        return attributes;
    }

    /// <summary>
    /// 把权限声明转成大脑下发的特性载荷
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="typeName">声明类型全名</param>
    /// <param name="attribute">权限声明特性</param>
    /// <returns>特性发现结果</returns>
    private static FurionPluginAttributedType CreateAttributedType(string pluginId, string typeName, FurionPermissionAttribute attribute)
    {
        var data = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["permission"] = attribute.Permission,
            ["displayName"] = attribute.DisplayName
        };
        if (attribute.Description is not null)
        {
            data["Description"] = attribute.Description;
        }

        return new FurionPluginAttributedType(
            pluginId,
            typeName,
            typeof(FurionPermissionAttribute).FullName!,
            JsonSerializer.Serialize(data));
    }
}
