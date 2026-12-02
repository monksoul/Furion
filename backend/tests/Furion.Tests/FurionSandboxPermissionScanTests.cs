// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Plugins.Scanning;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Tests;

/// <summary>
/// 管理控制台权限声明的生产扫描测试
/// </summary>
/// <remarks>
/// 权限目录由大脑扫描面按 <see cref="FurionPermissionAttribute" /> 声明生成。
/// <c>plugins.manage</c> 的承载类型必须是非抽象普通类型，且不是控制器。
/// </remarks>
public sealed class FurionSandboxPermissionScanTests
{
    /// <summary>
    /// 管理控制台插件标识
    /// </summary>
    private const string PluginId = "furion-sandbox";

    /// <summary>
    /// 验证 <c>plugins.manage</c> 经生产扫描进入权限声明清单
    /// </summary>
    [Test]
    public async Task ManagePlugins_IsDeclaredInProductionCatalog()
    {
        var assembly = Assembly.Load("Furion.Sandbox");
        var carrier = assembly.GetType("Furion.Sandbox.FurionSandboxPermissions+PermissionDeclaration", throwOnError: true)!;
        var host = new ProbePluginHost(PluginId, assembly);
        var hub = new FurionDiscoveryHub();
        await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly(PluginId, assembly));
        var scanner = new FurionPluginTypeScanner(host, hub);

        var found = scanner.ScanAttributedTypes(new FurionPluginAttributeScanRequest(PluginId, typeof(FurionPermissionAttribute)));

        var manage = (await Assert.That(found).HasSingleItem(
            item => item.TypeFullName == carrier.FullName
                && item.Declaration.Contains("plugins.manage", StringComparison.Ordinal)))!;
        await Assert.That(manage.Declaration).Contains("Manage plugins");
        await Assert.That(carrier.IsAbstract).IsFalse()
            .Because("the production scan skips abstract types, so the declaration carrier must be concrete");
        await Assert.That(typeof(ControllerBase).IsAssignableFrom(carrier)).IsFalse()
            .Because("a class-level declaration on a controller would change the authorization requirement of every action");
        await Assert.That(found.Select(static item => item.Declaration))
            .Contains(data => data.Contains("plugins.view", StringComparison.Ordinal));
    }

    /// <summary>
    /// 生产扫描用插件宿主桩
    /// </summary>
    private sealed class ProbePluginHost : IFurionPluginHost
    {
        /// <summary>
        /// 插件程序集映射
        /// </summary>
        private readonly Dictionary<string, Assembly> _assemblies;

        /// <summary>
        /// 初始化插件宿主桩
        /// </summary>
        /// <param name="pluginId">插件标识</param>
        /// <param name="assembly">插件入口程序集</param>
        public ProbePluginHost(string pluginId, Assembly assembly)
        {
            _assemblies = new Dictionary<string, Assembly>(StringComparer.Ordinal) { [pluginId] = assembly };
            Info = [new FurionActivePluginSnapshot(pluginId, FurionTestVersions.CurrentFrameworkVersion(), assembly.GetName().Name!)];
        }

        /// <summary>
        /// 已激活插件清单
        /// </summary>
        public IReadOnlyList<FurionActivePluginSnapshot> Info { get; }

        /// <inheritdoc />
        public Assembly? GetAssembly(string pluginId) => _assemblies.TryGetValue(pluginId, out var assembly) ? assembly : null;

        /// <inheritdoc />
        public IReadOnlyList<FurionActivePluginSnapshot> GetAssemblies() => Info;

        /// <inheritdoc />
        public Task ActivateAsync(FurionPluginRecord record, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task ActivateDeveloperAsync(FurionPluginRecord record, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task DeactivateAsync(FurionPluginRecord record, FurionDiscoveryRetireReason reason = FurionDiscoveryRetireReason.Disabled, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public object? GetPlugin(string pluginId) => throw new NotSupportedException();

        /// <inheritdoc />
        public bool IsQuarantined(string pluginId) => false;

        /// <inheritdoc />
        public FurionPluginActivationFailure? ConsumeActivationAttempt(string pluginId) => null;
    }
}
