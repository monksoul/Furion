// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 大脑配置选项的校验测试
/// </summary>
/// <remarks>
/// 覆盖目录、包大小、插件限时与策略成员的边界值。
/// 校验失败一律抛参数异常，参数名就是属性名。
/// 控制器选项校验一次后集合冻结为只读。
/// </remarks>
public sealed class FurionOptionsTests
{
    /// <summary>
    /// 验证插件目录为空时抛出参数异常
    /// </summary>
    [Test]
    public async Task Validate_EmptyPluginsDirectory_ThrowsArgumentException()
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                InstallDirectory = " "
            }
        };

        var exception = (await Assert.That(() => options.Validate()).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("InstallDirectory");
    }

    /// <summary>
    /// 验证空白分发目录被拒绝
    /// </summary>
    [Test]
    public async Task Validate_BlankBundledPluginsDirectory_ThrowsArgumentException()
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                BundledDirectory = " "
            }
        };

        var exception = (await Assert.That(() => options.Validate()).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("BundledDirectory");
    }

    /// <summary>
    /// 验证 IP 限流参数非正数被拒绝且停用时不校验
    /// </summary>
    [Test]
    public async Task Validate_InvalidIpRateLimit_ThrowsArgumentOutOfRangeException()
    {
        var nonPositiveLimit = new FurionOptions
        {
            RequestSecurity = new FurionRequestSecurityOptions
            {
                IpRateLimitPermitLimit = 0
            }
        };
        await Assert.That((await Assert.That(() => nonPositiveLimit.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!.ParamName).IsEqualTo("IpRateLimitPermitLimit");

        var nonPositiveWindow = new FurionOptions
        {
            RequestSecurity = new FurionRequestSecurityOptions
            {
                IpRateLimitWindow = TimeSpan.Zero
            }
        };
        await Assert.That((await Assert.That(() => nonPositiveWindow.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!.ParamName).IsEqualTo("IpRateLimitWindow");

        var disabled = new FurionOptions
        {
            RequestSecurity = new FurionRequestSecurityOptions
            {
                IpRateLimitEnabled = false
            }
        };
        disabled.Validate();
    }

    /// <summary>
    /// 验证控制器选项校验后集合冻结为只读
    /// </summary>
    [Test]
    public async Task Validate_FreezesControllerCollections()
    {
        var controllers = new FurionControllerOptions();
        controllers.Validate();

        await Assert.That(() => controllers.SetVerb("Custom", "GET")).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => controllers.AddRouteSuffix("Handler")).ThrowsExactly<NotSupportedException>();
    }

    /// <summary>
    /// 验证校验后顶层分组选项冻结
    /// </summary>
    [Test]
    public async Task Validate_FreezesTopLevelOptions()
    {
        var options = new FurionOptions();
        options.Validate();

        await Assert.That(() => options.PluginHost = new FurionPluginHostOptions()).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => options.RoutePrefix = "/apps").ThrowsExactly<NotSupportedException>();
        await Assert.That(() => options.RequestSecurity = new FurionRequestSecurityOptions()).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => options.PluginCall = new FurionPluginCallOptions()).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => options.Observability = new FurionObservabilityOptions()).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => options.Controllers = new FurionControllerOptions()).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => options.Modules = new FurionModuleOptions()).ThrowsExactly<NotSupportedException>();
    }

    /// <summary>
    /// 验证观测分组校验后冻结
    /// </summary>
    [Test]
    public async Task Validate_FreezesObservabilityOptions()
    {
        var options = new FurionObservabilityOptions();
        options.Validate();

        await Assert.That(() => options.EventBufferMaxSize = 100).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => options.StartupBanner = false).ThrowsExactly<NotSupportedException>();
    }

    /// <summary>
    /// 验证安全分组校验后冻结并校验宿主域标识
    /// </summary>
    [Test]
    public async Task Validate_SecurityOptions_ValidatesHostRealmAndFreezes()
    {
        var options = new FurionSecurityOptions();
        await Assert.That(options.HostRealmPluginId).IsEqualTo(FurionDefaults.DefaultHostRealmPluginId);

        options.Validate();
        await Assert.That(() => options.HostRealmPluginId = "acme-auth").ThrowsExactly<NotSupportedException>();

        var invalid = new FurionOptions { Security = new FurionSecurityOptions { HostRealmPluginId = "Bad Realm" } };
        var exception = (await Assert.That(() => invalid.Validate()).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("HostRealmPluginId");
    }

    /// <summary>
    /// 验证请求安全分组校验后冻结
    /// </summary>
    [Test]
    public async Task Validate_FreezesRequestSecurityOptions()
    {
        var options = new FurionRequestSecurityOptions();
        options.Validate();

        await Assert.That(() => options.IpRateLimitEnabled = false).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => options.SignatureReplayWindow = TimeSpan.FromSeconds(60)).ThrowsExactly<NotSupportedException>();
    }

    /// <summary>
    /// 验证插件互调分组校验后冻结
    /// </summary>
    [Test]
    public async Task Validate_FreezesPluginCallOptions()
    {
        var options = new FurionPluginCallOptions();
        options.Validate();

        await Assert.That(() => options.MaxDepth = 4).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => options.EndpointClientBaseUrl = "http://localhost:5000").ThrowsExactly<NotSupportedException>();
    }

    /// <summary>
    /// 验证插件宿主分组校验后冻结
    /// </summary>
    [Test]
    public async Task Validate_FreezesPluginHostOptions()
    {
        var options = new FurionPluginHostOptions();
        options.Validate();

        await Assert.That(() => options.InstallDirectory = "other-plugins").ThrowsExactly<NotSupportedException>();
        await Assert.That(() => options.MaxCleanupAttempts = 3).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => options.TrustedAuthors = ["AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"]).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => options.DeveloperPaths = ["/tmp/plugin"]).ThrowsExactly<NotSupportedException>();
        var furionOptions = new FurionOptions();
        furionOptions.Validate();
        await Assert.That(furionOptions.CacheEviction.Enabled).IsTrue();
        await Assert.That(() => furionOptions.CacheEviction.Enabled = false).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => ((IList<string>)furionOptions.CacheEviction.DisabledRules).Add("mvc")).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => ((IList<string>)furionOptions.CacheEviction.StaticSweepTargets).Add("Demo.Cache")).ThrowsExactly<NotSupportedException>();
    }

    /// <summary>
    /// 验证选项校验入口只对程序集内部可见
    /// </summary>
    /// <remarks>
    /// <c>Validate</c> 执行冻结副作用，只对程序集内部可见。
    /// </remarks>
    [Test]
    public async Task Validate_IsInternalOnly()
    {
        var publicValidates = new List<string>();
        var internalValidates = 0;
        foreach (var type in typeof(FurionOptions).Assembly.GetExportedTypes())
        {
            var publicMethod = type.GetMethod("Validate", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (publicMethod is not null)
            {
                publicValidates.Add(type.FullName!);
            }

            if (type.GetMethod("Validate", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly) is not null)
            {
                internalValidates++;
            }
        }

        await Assert.That(internalValidates).IsGreaterThan(0);
        await Assert.That(publicValidates).IsEmpty().Because(string.Join(Environment.NewLine, publicValidates));
    }

    /// <summary>
    /// 验证签名重放窗口必须是整秒且至少一秒
    /// </summary>
    [Test]
    public async Task SignatureReplayWindow_SubSecondOrFractional_Rejected()
    {
        var subSecond = new FurionOptions
        {
            RequestSecurity = new FurionRequestSecurityOptions { SignatureReplayWindow = TimeSpan.FromMilliseconds(500) }
        };
        await Assert.That(() => subSecond.Validate()).ThrowsExactly<ArgumentOutOfRangeException>();

        var fractional = new FurionOptions
        {
            RequestSecurity = new FurionRequestSecurityOptions { SignatureReplayWindow = TimeSpan.FromSeconds(1.5) }
        };
        await Assert.That(() => fractional.Validate()).ThrowsExactly<ArgumentOutOfRangeException>();
    }

    /// <summary>
    /// 验证路由前缀归一化并拒绝根路径、API 前缀与非法段
    /// </summary>
    [Test]
    public async Task Validate_RoutePrefix_NormalizesAndRejectsReservedRoots()
    {
        await Assert.That(new FurionOptions { RoutePrefix = "/apps/" }.RoutePrefix).IsEqualTo("/apps");
        await Assert.That(new FurionOptions { RoutePrefix = "apps" }.RoutePrefix).IsEqualTo("/apps");
        await Assert.That(new FurionOptions { RoutePrefix = "/_plugins" }.RoutePrefix).IsEqualTo("/_plugins");

        var root = (await Assert.That(() => new FurionOptions { RoutePrefix = "/" }).ThrowsExactly<ArgumentException>())!;
        await Assert.That(root.ParamName).IsEqualTo("RoutePrefix");
        var api = (await Assert.That(() => new FurionOptions { RoutePrefix = "/api" }).ThrowsExactly<ArgumentException>())!;
        await Assert.That(api.ParamName).IsEqualTo("RoutePrefix");
        await Assert.That(() => new FurionOptions { RoutePrefix = "/furion/../escape" }).ThrowsExactly<ArgumentException>();
        await Assert.That(() => new FurionOptions { RoutePrefix = "/furion\\escape" }).ThrowsExactly<ArgumentException>();
        await Assert.That(() => new FurionOptions { RoutePrefix = "/furion:escape" }).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证数据目录为空时抛出参数异常
    /// </summary>
    [Test]
    public async Task Validate_EmptyDataDirectory_ThrowsArgumentException()
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DataDirectory = " "
            }
        };

        var exception = (await Assert.That(() => options.Validate()).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("DataDirectory");
    }

    /// <summary>
    /// 验证包大小上限非正数时抛出越界异常
    /// </summary>
    /// <param name="size">包大小上限</param>
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    public async Task Validate_NonPositivePackageSize_ThrowsArgumentOutOfRangeException(long size)
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                MaxPackageSizeBytes = size
            }
        };

        var exception = (await Assert.That(() => options.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("MaxPackageSizeBytes");
    }

    /// <summary>
    /// 验证非正数插件限时与调用深度被拒绝
    /// </summary>
    /// <param name="seconds">非正数用例取值</param>
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    public async Task Validate_NonPositiveWatchdogTimeouts_ThrowArgumentOutOfRangeException(int seconds)
    {
        var exception = (await Assert.That(() => new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                StartupTimeout = TimeSpan.FromSeconds(seconds)
            }
        }.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("StartupTimeout");
        var exception2 = (await Assert.That(() => new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                ShutdownTimeout = TimeSpan.FromSeconds(seconds)
            }
        }.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("ShutdownTimeout");
        var exception3 = (await Assert.That(() => new FurionOptions
        {
            PluginCall = new FurionPluginCallOptions
            {
                InvocationTimeout = TimeSpan.FromSeconds(seconds)
            }
        }.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("InvocationTimeout");
        var exception4 = (await Assert.That(() => new FurionOptions
        {
            PluginCall = new FurionPluginCallOptions
            {
                MaxDepth = seconds
            }
        }.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!;
        await Assert.That(exception4.ParamName).IsEqualTo("MaxDepth");
    }

    /// <summary>
    /// 验证默认配置校验后保留默认值且允许空分发目录
    /// </summary>
    [Test]
    public async Task Validate_ValidOptions_DoesNotThrow()
    {
        var options = new FurionOptions();

        options.Validate();

        await Assert.That(options.PluginHost.InstallDirectory).IsEqualTo("furion-plugins");
        await Assert.That(options.PluginHost.DataDirectory).IsEqualTo("furion-data");
        await Assert.That(options.PluginHost.MaxPackageSizeBytes).IsEqualTo(100 * 1024 * 1024);
        await Assert.That(options.PluginHost.BundledDirectory).IsEqualTo(Path.Combine(AppContext.BaseDirectory, "furion-bundled"));
        await Assert.That(options.PluginHost.RequirePackageIntegrity).IsTrue();
        await Assert.That(options.PluginHost.StartupTimeout).IsEqualTo(TimeSpan.FromSeconds(30));
        await Assert.That(options.PluginHost.ShutdownTimeout).IsEqualTo(TimeSpan.FromSeconds(15));
        await Assert.That(options.PluginCall.InvocationTimeout).IsEqualTo(TimeSpan.FromSeconds(30));
        await Assert.That(options.PluginCall.MaxDepth).IsEqualTo(FurionDefaults.MaxPluginCallDepth);
        new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                BundledDirectory = null
            }
        }.Validate();
    }

    /// <summary>
    /// 验证外部登录回调基地址拒绝带路径、查询、片段与非 HTTP 地址
    /// </summary>
    /// <param name="value">待校验地址</param>
    [Test]
    [Arguments("https://app.example.com/base")]
    [Arguments("https://app.example.com?x=1")]
    [Arguments("https://app.example.com#frag")]
    [Arguments("ftp://app.example.com")]
    public async Task Validate_AuthenticationCallbackBaseUrlWithPathOrQuery_ThrowsArgumentException(string value)
    {
        var options = new FurionOptions
        {
            RequestSecurity = new FurionRequestSecurityOptions
            {
                AuthenticationCallbackBaseUrl = value
            }
        };

        await Assert.That(options.Validate).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证不带路径的外部登录回调基地址被接受
    /// </summary>
    [Test]
    public async Task Validate_AuthenticationCallbackBaseUrlWithoutPath_DoesNotThrow()
    {
        var options = new FurionOptions
        {
            RequestSecurity = new FurionRequestSecurityOptions
            {
                AuthenticationCallbackBaseUrl = "https://app.example.com"
            }
        };

        await Assert.That(options.Validate).ThrowsNothing();
    }

    /// <summary>
    /// 验证策略成员默认值符合声明
    /// </summary>
    [Test]
    public async Task PolicyDefaults_AreSane()
    {
        var options = new FurionOptions();
        await Assert.That(options.RequestSecurity.SignatureReplayWindow).IsEqualTo(TimeSpan.FromMinutes(5));
        await Assert.That(options.RequestSecurity.SignatureNonceCleanupInterval).IsEqualTo(256);
        await Assert.That(options.PluginHost.PendingCleanupSweepInterval).IsEqualTo(TimeSpan.FromSeconds(30));
        options.Validate();
    }

    /// <summary>
    /// 验证策略成员非法值被拒绝
    /// </summary>
    [Test]
    public async Task PolicyInvalidValues_Throw()
    {
        await Assert.That(() => new FurionOptions
        {
            RequestSecurity = new FurionRequestSecurityOptions
            {
                SignatureReplayWindow = TimeSpan.Zero
            }
        }.Validate()).ThrowsExactly<ArgumentOutOfRangeException>();
        await Assert.That(() => new FurionOptions
        {
            RequestSecurity = new FurionRequestSecurityOptions
            {
                SignatureNonceCleanupInterval = 0
            }
        }.Validate()).ThrowsExactly<ArgumentOutOfRangeException>();
        await Assert.That(() => new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PendingCleanupSweepInterval = TimeSpan.Zero
            }
        }.Validate()).ThrowsExactly<ArgumentOutOfRangeException>();
        await Assert.That(() => new FurionOptions
        {
            PluginCall = new FurionPluginCallOptions
            {
                EndpointClientMaxBodyBytes = 0
            }
        }.Validate()).ThrowsExactly<ArgumentOutOfRangeException>();
        await Assert.That(() => new FurionOptions
        {
            PluginCall = new FurionPluginCallOptions
            {
                EndpointClientMaxResponseBytes = (long)int.MaxValue + 1
            }
        }.Validate()).ThrowsExactly<ArgumentOutOfRangeException>();
        await Assert.That(() => new FurionOptions
        {
            PluginCall = new FurionPluginCallOptions
            {
                EndpointClientBaseUrl = "https://example.com/base?token=secret"
            }
        }.Validate()).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证配置节按分组节点绑定
    /// </summary>
    [Test]
    public async Task Bind_GroupedKeys_PopulateGroups()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Furion:RoutePrefix"] = "/brain",
                ["Furion:PluginHost:DataDirectory"] = "data",
                ["Furion:PluginHost:PackageTrustPolicy"] = "Warn",
                ["Furion:RequestSecurity:RequireSignature"] = "false",
                ["Furion:PluginCall:MaxDepth"] = "3",
                ["Furion:Observability:LogBufferMaxSize"] = "128"
            })
            .Build();

        var options = configuration.GetSection("Furion").Get<FurionOptions>()!;

        await Assert.That(options.RoutePrefix).IsEqualTo("/brain");
        await Assert.That(options.PluginHost.DataDirectory).IsEqualTo("data");
        await Assert.That(options.PluginHost.PackageTrustPolicy).IsEqualTo(FurionPackageTrustPolicy.Warn);
        await Assert.That(options.RequestSecurity.RequireSignature).IsFalse();
        await Assert.That(options.PluginCall.MaxDepth).IsEqualTo(3);
        await Assert.That(options.Observability.LogBufferMaxSize).IsEqualTo(128);
    }

    /// <summary>
    /// 验证受信作者指纹校验后转为大写
    /// </summary>
    [Test]
    public async Task Validate_TrustedAuthorsLowercase_Normalized()
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                TrustedAuthors = ["aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"]
            }
        };

        options.Validate();

        await Assert.That((await Assert.That(options.PluginHost.TrustedAuthors).HasSingleItem())!).IsEqualTo("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA");
    }

    /// <summary>
    /// 验证分组选项不接受空值
    /// </summary>
    [Test]
    public async Task Groups_NullValue_Throws()
    {
        var options = new FurionOptions();

        await Assert.That(() => options.PluginHost = null!).ThrowsExactly<ArgumentNullException>();
        await Assert.That(() => options.RequestSecurity = null!).ThrowsExactly<ArgumentNullException>();
        await Assert.That(() => options.PluginCall = null!).ThrowsExactly<ArgumentNullException>();
        await Assert.That(() => options.Observability = null!).ThrowsExactly<ArgumentNullException>();
        await Assert.That(() => options.Controllers = null!).ThrowsExactly<ArgumentNullException>();
        await Assert.That(() => options.Modules = null!).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证快照复制分组实例与列表
    /// </summary>
    [Test]
    public async Task Snapshot_ClonesGroupsAndLists()
    {
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                TrustedAuthors = ["AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"],
                DeveloperPaths = ["/tmp/plugin"]
            }
        };

        var snapshot = options.Snapshot();

        await Assert.That(snapshot).IsNotSameReferenceAs(options);
        await Assert.That(snapshot.PluginHost).IsNotSameReferenceAs(options.PluginHost);
        await Assert.That(snapshot.RequestSecurity).IsNotSameReferenceAs(options.RequestSecurity);
        await Assert.That(snapshot.PluginCall).IsNotSameReferenceAs(options.PluginCall);
        await Assert.That(snapshot.Observability).IsNotSameReferenceAs(options.Observability);
        await Assert.That(snapshot.PluginHost.TrustedAuthors).IsNotSameReferenceAs(options.PluginHost.TrustedAuthors);
        await Assert.That(snapshot.PluginHost.DeveloperPaths).IsNotSameReferenceAs(options.PluginHost.DeveloperPaths);
        await Assert.That(snapshot.PluginHost.DataDirectory).IsEqualTo("furion-data");
    }
}
