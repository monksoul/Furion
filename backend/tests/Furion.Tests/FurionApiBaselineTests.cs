// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 公开 API 基线测试
/// </summary>
/// <remarks>
/// 实现细节常量不进入公开面，线协议常量保持公开。
/// </remarks>
public sealed class FurionApiBaselineTests
{
    /// <summary>
    /// 验证实现细节常量不对外公开
    /// </summary>
    [Test]
    public async Task Defaults_ExposeOnlyWireContractConstants()
    {
        var publicFields = typeof(FurionDefaults).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(field => field.Name)
            .ToHashSet(StringComparer.Ordinal);

        string[] implementationDetails =
        [
            nameof(FurionDefaults.PluginStartupTimeout),
            nameof(FurionDefaults.PluginShutdownTimeout),
            nameof(FurionDefaults.PluginRequestDisposeTimeout),
            nameof(FurionDefaults.PluginCallKeyBytes),
            nameof(FurionDefaults.PluginCallNonceBytes),
            nameof(FurionDefaults.PluginCallReplayWindowSeconds),
            nameof(FurionDefaults.MaxPluginCallDepth),
            nameof(FurionDefaults.DefaultMaxPackageSizeBytes),
            nameof(FurionDefaults.PluginViewRoot),
            nameof(FurionDefaults.FixedProcessMountSegment),
            nameof(FurionDefaults.ProtectedConfigurationKeyMarkers),
            nameof(FurionDefaults.WatchdogActiveGuardLimit),
            nameof(FurionDefaults.WatchdogGlobalRecordLimit),
            nameof(FurionDefaults.WatchdogPerPluginRecordLimit),
            nameof(FurionDefaults.WatchdogQueryResultLimit),
            nameof(FurionDefaults.DiscoveryGlobalRecordLimit),
            nameof(FurionDefaults.DiscoveryPerPluginRecordLimit),
            nameof(FurionDefaults.DiscoveryQueryResultLimit),
            nameof(FurionDefaults.MaxConfigurationKeyLength),
            nameof(FurionDefaults.MaxPluginConfigurationDepth),
            nameof(FurionDefaults.PluginInvocationTimeout),
            nameof(FurionDefaults.MaxFrontendScripts),
            nameof(FurionDefaults.MaxFrontendScriptTitleLength),
            nameof(FurionDefaults.MaxFrontendScriptContentLength),
            nameof(FurionDefaults.MaxFrontendScriptsTotalLength)
        ];

        foreach (var name in implementationDetails)
        {
            await Assert.That(publicFields).DoesNotContain(name)
                .Because($"{name} is an implementation detail and must not widen the public contract surface");
        }

        string[] wireContracts =
        [
            nameof(FurionDefaults.PluginPackageExtension),
            nameof(FurionDefaults.PluginPackageMimeType),
            nameof(FurionDefaults.ManifestFileName),
            nameof(FurionDefaults.PluginChannelTokenVariable),
            nameof(FurionDefaults.RequestSignatureHeader),
            nameof(FurionDefaults.PluginCallSignatureHeader),
            nameof(FurionDefaults.PermissionClaimType),
            nameof(FurionDefaults.TenantClaimType),
            nameof(FurionDefaults.EventHandlerTimeout),
            nameof(FurionDefaults.MaxSignedBodyBytes),
            nameof(FurionDefaults.MaxPluginConfigurationDocumentLength),
            nameof(FurionDefaults.RestartWaitVariable),
            nameof(FurionDefaults.SecretConfigurationKeyMarkers)
        ];

        foreach (var name in wireContracts)
        {
            await Assert.That(publicFields).Contains(name)
                .Because($"{name} is part of the documented contract and must stay public");
        }
    }
}
