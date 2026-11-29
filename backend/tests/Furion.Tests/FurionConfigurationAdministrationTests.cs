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
    /// 检视分层登记全部叶子键，命中机密词的键值打码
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
    /// 运行时显式标记为机密的键，即便名字不命中机密词也打码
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
    /// 验证含机密键的检视以信息级记录打码数量，且全量节的占位文案正确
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
    /// 写入全局键立刻生效，被更靠后提供程序盖住的来源标记为遮蔽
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
    /// 传入节路径时只检视这一节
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
    /// 未挂载运行时配置源时管理面不可用，检视返回空清单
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
    /// 受保护键不允许在运行时改写，写入时抛出 protected_key 异常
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
    /// 环境变量来源的 URL 凭据值按值形态打码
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
    /// 环境变量来源的普通值可检视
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
