// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 全局配置管理面测试
/// </summary>
/// <remarks>
/// 覆盖分层检视、机密词与运行时标记双重打码、全局写入与遮蔽标记。
/// </remarks>
public sealed class FurionConfigurationAdministrationTests
{
    /// <summary>
    /// 验证检视列出全部叶子键并打码机密词键
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_ListsLayeredEntriesAndMasksSecretWords(CancellationToken cancellationToken)
    {
        var root = BuildRoot();
        var administration = new FurionConfigurationAdministration(root);

        await Assert.That(administration.IsAvailable).IsTrue();
        var entries = await administration.InspectAsync(cancellationToken: cancellationToken);

        var name = entries.Single(static entry => entry.Key == "Furion:Plugins:demo:Name");
        await Assert.That(name.IsSecret).IsFalse();
        await Assert.That(name.Value).IsEqualTo("demo-name");

        var secret = entries.Single(static entry => entry.Key == "Furion:Plugins:demo:TokenSigningSecret");
        await Assert.That(secret.IsSecret).IsTrue();
        await Assert.That(secret.Value).IsNull();
    }

    /// <summary>
    /// 验证名字不命中机密词的运行时机密键也打码
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_MasksKeysMarkedSecretAtRuntime(CancellationToken cancellationToken)
    {
        var root = BuildRoot();
        var administration = new FurionConfigurationAdministration(root);

        await Assert.That(await administration.SetAsync("Furion:Plugins:demo:Custom", "hidden", isSecret: true, cancellationToken: cancellationToken)).IsTrue();

        var entries = await administration.InspectAsync(cancellationToken: cancellationToken);
        var custom = entries.Single(static entry => entry.Key == "Furion:Plugins:demo:Custom");
        await Assert.That(custom.IsSecret).IsTrue();
        await Assert.That(custom.Value).IsNull();
    }

    /// <summary>
    /// 验证含机密键的检视在信息级记录打码数量
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_SecretKeys_LogsMaskedInspectionAtInformationLevel(CancellationToken cancellationToken)
    {
        var root = BuildRoot();
        var logger = new RecordingLogger();
        var administration = new FurionConfigurationAdministration(root, logger);

        _ = await administration.InspectAsync(cancellationToken: cancellationToken);

        var entry = (await Assert.That(logger.Entries).HasSingleItem())!;
        await Assert.That(entry.Level).IsEqualTo(LogLevel.Information);
        await Assert.That(entry.Message).Contains("section=(all)");
        await Assert.That(entry.Message).Contains("maskedSecretKeyCount=1");
        await Assert.That(entry.Message).DoesNotContain("Sensitive configuration was read");
    }

    /// <summary>
    /// 验证写入全局键立刻生效且被盖住的来源标记遮蔽
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Set_WritesGlobalKeyAndMarksOverriddenSource(CancellationToken cancellationToken)
    {
        var root = BuildRoot();
        var administration = new FurionConfigurationAdministration(root);

        await Assert.That(await administration.SetAsync("Furion:Plugins:demo:Name", "runtime-name", cancellationToken: cancellationToken)).IsTrue();

        var entries = await administration.InspectAsync(cancellationToken: cancellationToken);
        var nameRows = entries.Where(static entry => entry.Key == "Furion:Plugins:demo:Name").ToArray();
        await Assert.That(nameRows).Count().IsEqualTo(2);
        await Assert.That(nameRows).Contains(static entry => entry.Value == "runtime-name" && !entry.IsOverridden);
        await Assert.That(nameRows).Contains(static entry => entry.Value == "demo-name" && entry.IsOverridden);
    }

    /// <summary>
    /// 验证传入节路径时只检视该节
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_FiltersBySection(CancellationToken cancellationToken)
    {
        var root = BuildRoot();
        var administration = new FurionConfigurationAdministration(root);

        var entries = await administration.InspectAsync("Furion:Plugins:demo", cancellationToken);

        foreach (var entry in entries)
        {
            await Assert.That(entry.Key).StartsWith("Furion:Plugins:demo");
        }
    }

    /// <summary>
    /// 验证未挂载配置源时检视返回空且写入抛出
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Unavailable_InspectReturnsEmptyAndSetThrows(CancellationToken cancellationToken)
    {
        var root = new ConfigurationBuilder().Build();
        var administration = new FurionConfigurationAdministration(root);

        await Assert.That(administration.IsAvailable).IsFalse();
        var entries = await administration.InspectAsync(cancellationToken: cancellationToken);
        await Assert.That(entries).IsEmpty();
        await Assert.That(() => administration.SetAsync("Furion:Plugins:demo:Name", "x", cancellationToken: cancellationToken)).ThrowsExactly<FurionConfigurationException>();
    }

    /// <summary>
    /// 验证受保护键写入时抛出 protected_key 异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Set_ProtectedKey_ThrowsProtectedKey(CancellationToken cancellationToken)
    {
        var root = BuildRoot();
        var administration = new FurionConfigurationAdministration(root);

        var exception = (await Assert.That(() => administration.SetAsync("Furion:Plugins:furion-identity:TokenSigningSecret", "changed", cancellationToken: cancellationToken)).ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo("configuration.protected_key");
    }

    /// <summary>
    /// 验证环境变量来源的凭据值按值形态打码
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_EnvironmentVariableWithUrlCredential_IsMaskedByValue(CancellationToken cancellationToken)
    {
        const string environmentVariable = "FURION_TEST_M02_DATABASE_URL";
        const string configurationKey = "DATABASE_URL";
        Environment.SetEnvironmentVariable(environmentVariable, "postgres://admin:secret@db.internal/app");
        try
        {
            var builder = new ConfigurationBuilder();
            builder.AddEnvironmentVariables("FURION_TEST_M02_");
            builder.AddFurionConfiguration();
            var administration = new FurionConfigurationAdministration(builder.Build());

            var entries = await administration.InspectAsync(cancellationToken: cancellationToken);

            var entry = (await Assert.That(entries).HasSingleItem(candidate => candidate.Key == configurationKey))!;
            await Assert.That(entry.Origin).IsEqualTo("EnvironmentVariables");
            await Assert.That(entry.IsSecret).IsTrue();
            await Assert.That(entry.Value).IsNull();
            await Assert.That(entry.IsConfigured).IsTrue();
        }
        finally
        {
            Environment.SetEnvironmentVariable(environmentVariable, null);
        }
    }

    /// <summary>
    /// 验证配置值按凭据形态判定机密
    /// </summary>
    /// <param name="value">配置值</param>
    /// <param name="expectedSecret">期望是否按机密处理</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("postgres://admin:secret@db.internal/app", true)]
    [Arguments("Server=db;Database=app;User Id=sa;Password=secret;", true)]
    [Arguments("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ1c2VyIn0.signature", true)]
    [Arguments("sk-proj-abcdefghijklmnop", true)]
    [Arguments("Bearer abcdefghijklmnopqrstuvwxyz", true)]
    [Arguments("https://example.com/path", false)]
    [Arguments(@"C:\tools", false)]
    public async Task Inspect_ValueShape_IsClassified(string value, bool expectedSecret, CancellationToken cancellationToken)
    {
        var builder = new ConfigurationBuilder();
        builder.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FURION_TEST_VALUE"] = value
        });
        builder.AddFurionConfiguration();
        var administration = new FurionConfigurationAdministration(builder.Build());

        var entries = await administration.InspectAsync(cancellationToken: cancellationToken);

        var entry = (await Assert.That(entries).HasSingleItem(candidate => candidate.Key == "FURION_TEST_VALUE"))!;
        await Assert.That(entry.IsSecret).IsEqualTo(expectedSecret);
        if (expectedSecret)
        {
            await Assert.That(entry.Value).IsNull();
        }
        else
        {
            await Assert.That(entry.Value).IsEqualTo(value);
        }
    }

    /// <summary>
    /// 验证环境变量来源的普通值可检视
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Inspect_PlainEnvironmentVariable_IsVisible(CancellationToken cancellationToken)
    {
        const string environmentVariable = "FURION_TEST_M03_TOOLS_PATH";
        const string configurationKey = "TOOLS_PATH";
        Environment.SetEnvironmentVariable(environmentVariable, @"C:\tools");
        try
        {
            var builder = new ConfigurationBuilder();
            builder.AddEnvironmentVariables("FURION_TEST_M03_");
            builder.AddFurionConfiguration();
            var administration = new FurionConfigurationAdministration(builder.Build());

            var entries = await administration.InspectAsync(cancellationToken: cancellationToken);

            var entry = (await Assert.That(entries).HasSingleItem(candidate => candidate.Key == configurationKey))!;
            await Assert.That(entry.Origin).IsEqualTo("EnvironmentVariables");
            await Assert.That(entry.IsSecret).IsFalse();
            await Assert.That(entry.Value).IsEqualTo(@"C:\tools");
        }
        finally
        {
            Environment.SetEnvironmentVariable(environmentVariable, null);
        }
    }

    /// <summary>
    /// 验证租户安全策略键不允许运行时改写
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Set_TenantSecurityPolicyKey_ThrowsProtectedKey(CancellationToken cancellationToken)
    {
        var administration = new FurionConfigurationAdministration(BuildRoot());

        var exception = (await Assert.That(() => administration.SetAsync("Furion:Tenant:AllowUnauthenticatedHeader", "true", cancellationToken: cancellationToken)).ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionConfigurationException.ProtectedKeyCode)
            .Because("tenant header trust policy must only change in configuration files and require a restart.");
    }

    /// <summary>
    /// 验证请求安全节不允许运行时改写
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Set_RequestSecuritySection_IsRejected(CancellationToken cancellationToken)
    {
        var administration = new FurionConfigurationAdministration(BuildRoot());

        var exception = (await Assert.That(() => administration.SetAsync("Furion:RequestSecurity:RequireSignature", "false", cancellationToken: cancellationToken)).ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionConfigurationException.ProtectedKeyCode);
    }

    /// <summary>
    /// 构建含内存来源与运行时配置源的配置根
    /// </summary>
    /// <returns>配置根</returns>
    private static IConfigurationRoot BuildRoot()
    {
        var builder = new ConfigurationBuilder();
        builder.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Furion:Plugins:demo:Name"] = "demo-name",
            ["Furion:Plugins:demo:TokenSigningSecret"] = "super-secret"
        });
        builder.AddFurionConfiguration();
        return builder.Build();
    }

    /// <summary>
    /// 收集日志条目的测试记录器
    /// </summary>
    private sealed class RecordingLogger : ILogger
    {
        /// <summary>
        /// 已记录的日志条目
        /// </summary>
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));
    }
}
