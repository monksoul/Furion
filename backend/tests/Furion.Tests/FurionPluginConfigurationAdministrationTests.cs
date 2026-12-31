// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件配置节 JSON 文档管理面测试
/// </summary>
/// <remarks>
/// 覆盖文档读取与机密打码、整节替换、空值保留现有值与非法文档拒绝。
/// </remarks>
public sealed class FurionPluginConfigurationAdministrationTests
{
    /// <summary>
    /// 验证读取把扁平键拼成嵌套对象并打码机密键
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Read_ReturnsNestedDocumentAndMasksSecrets(CancellationToken cancellationToken)
    {
        var administration = new FurionPluginConfigurationAdministration(BuildRoot());

        var document = await administration.ReadAsync("demo", cancellationToken);

        await Assert.That(document.PluginId).IsEqualTo("demo");
        await Assert.That(document.SecretKeys).IsEquivalentTo(["TokenSigningSecret"]);
        using var parsed = JsonDocument.Parse(document.Json);
        await Assert.That(parsed.RootElement.GetProperty("Name").GetString()).IsEqualTo("demo-name");
        await Assert.That(parsed.RootElement.GetProperty("Smtp").GetProperty("Host").GetString()).IsEqualTo("smtp.example.com");
        await Assert.That(parsed.RootElement.GetProperty("TokenSigningSecret").ValueKind).IsEqualTo(JsonValueKind.Null);
    }

    /// <summary>
    /// 验证配置节不存在时返回空对象
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Read_MissingSection_ReturnsEmptyObject(CancellationToken cancellationToken)
    {
        var administration = new FurionPluginConfigurationAdministration(BuildRoot());

        var document = await administration.ReadAsync("absent", cancellationToken);

        await Assert.That(document.SecretKeys).IsEmpty();
        using var parsed = JsonDocument.Parse(document.Json);
        await Assert.That(parsed.RootElement.EnumerateObject().Count()).IsEqualTo(0);
    }

    /// <summary>
    /// 验证读取不越出插件配置节
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Read_DoesNotLeakOtherSections(CancellationToken cancellationToken)
    {
        var builder = new ConfigurationBuilder();
        builder.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Furion:Plugins:demo:Name"] = "demo-name",
            ["Furion:Plugins:other:Name"] = "other-name",
            ["Furion:RoutePrefix"] = "/furion"
        });
        builder.AddFurionConfiguration();
        var administration = new FurionPluginConfigurationAdministration(builder.Build());

        var document = await administration.ReadAsync("demo", cancellationToken);

        await Assert.That(document.Json).DoesNotContain("other-name");
        await Assert.That(document.Json).DoesNotContain("/furion");
    }

    /// <summary>
    /// 验证写入整节替换并立刻在配置上生效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_ReplacesSectionAndReloadsConfiguration(CancellationToken cancellationToken)
    {
        var root = BuildRoot();
        var provider = root.GetFurionConfiguration()!;
        var administration = new FurionPluginConfigurationAdministration(root);

        var changed = await administration.WriteAsync("demo", """{ "Smtp": { "Host": "mail.internal", "Port": 587 }, "Enabled": true }""", cancellationToken);

        await Assert.That(changed).IsGreaterThan(0);
        await Assert.That(root["Furion:Plugins:demo:Smtp:Host"]).IsEqualTo("mail.internal");
        await Assert.That(root["Furion:Plugins:demo:Smtp:Port"]).IsEqualTo("587");
        await Assert.That(root["Furion:Plugins:demo:Enabled"]).IsEqualTo("true");
        await Assert.That(provider.TryGet("Furion:Plugins:demo:Name", out _)).IsFalse();
        await Assert.That(root["Furion:Plugins:demo:Name"]).IsEqualTo("demo-name");
    }

    /// <summary>
    /// 验证数字、布尔、数组与 null 写入后读回保持原样
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_RoundTripsScalarsArraysAndNull(CancellationToken cancellationToken)
    {
        var root = BuildRoot();
        var administration = new FurionPluginConfigurationAdministration(root);
        const string json = "{ \"id\": 1, \"name\": \"furion\", \"address\": [\"广东省\", \"中山市\"], \"test\": true, \"age\": null, \"number\": 3.5 }";

        _ = await administration.WriteAsync("demo", json, cancellationToken);
        var document = await administration.ReadAsync("demo", cancellationToken);

        using var parsed = JsonDocument.Parse(document.Json);
        var element = parsed.RootElement;
        await Assert.That(element.GetProperty("id").ValueKind).IsEqualTo(JsonValueKind.Number);
        await Assert.That(element.GetProperty("id").GetInt32()).IsEqualTo(1);
        await Assert.That(element.GetProperty("name").GetString()).IsEqualTo("furion");
        await Assert.That(element.GetProperty("address").ValueKind).IsEqualTo(JsonValueKind.Array);
        await Assert.That(element.GetProperty("address").GetArrayLength()).IsEqualTo(2);
        await Assert.That(element.GetProperty("address")[0].GetString()).IsEqualTo("广东省");
        await Assert.That(element.GetProperty("test").ValueKind).IsEqualTo(JsonValueKind.True);
        await Assert.That(element.GetProperty("age").ValueKind).IsEqualTo(JsonValueKind.Null);
        await Assert.That(element.GetProperty("number").GetDouble()).IsEqualTo(3.5);
    }

    /// <summary>
    /// 验证两位下标数组写回仍是数组且顺序不变
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_LargeArray_RestoresArrayInOrder(CancellationToken cancellationToken)
    {
        var root = BuildRoot();
        var administration = new FurionPluginConfigurationAdministration(root);
        var items = Enumerable.Range(0, 12).Select(index => $"\"item-{index}\"").ToArray();
        var json = "{ \"Items\": [" + string.Join(", ", items) + "] }";

        _ = await administration.WriteAsync("demo", json, cancellationToken);
        var document = await administration.ReadAsync("demo", cancellationToken);

        using var parsed = JsonDocument.Parse(document.Json);
        var element = parsed.RootElement.GetProperty("Items");
        await Assert.That(element.ValueKind).IsEqualTo(JsonValueKind.Array);
        await Assert.That(element.GetArrayLength()).IsEqualTo(12);
        await Assert.That(element[10].GetString()).IsEqualTo("item-10");
    }

    /// <summary>
    /// 验证数组按下标拆成数字段
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_FlattensArraysToIndexedKeys(CancellationToken cancellationToken)
    {
        var root = BuildRoot();
        var administration = new FurionPluginConfigurationAdministration(root);

        _ = await administration.WriteAsync("demo", """{ "Recipients": ["a@example.com", "b@example.com"] }""", cancellationToken);

        await Assert.That(root["Furion:Plugins:demo:Recipients:0"]).IsEqualTo("a@example.com");
        await Assert.That(root["Furion:Plugins:demo:Recipients:1"]).IsEqualTo("b@example.com");
    }

    /// <summary>
    /// 验证值为空的键保留现有值并保留机密标记
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_NullLeaf_KeepsExistingValueAndSecretMarker(CancellationToken cancellationToken)
    {
        var root = BuildRoot();
        var provider = root.GetFurionConfiguration()!;
        _ = provider.Set("Furion:Plugins:demo:ApiKey", "hidden-value", FurionDefaults.BrainId, isSecret: true);
        var administration = new FurionPluginConfigurationAdministration(root);

        var document = await administration.ReadAsync("demo", cancellationToken);
        await Assert.That(document.SecretKeys).Contains("ApiKey");

        _ = await administration.WriteAsync("demo", document.Json, cancellationToken);

        await Assert.That(root["Furion:Plugins:demo:ApiKey"]).IsEqualTo("hidden-value");
        await Assert.That(provider.IsMarkedSecret("Furion:Plugins:demo:ApiKey")).IsTrue();
    }

    /// <summary>
    /// 验证写回未改动的文档不产生变更
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_UnchangedDocument_ReportsNoChange(CancellationToken cancellationToken)
    {
        var root = BuildRoot();
        var administration = new FurionPluginConfigurationAdministration(root);
        _ = await administration.WriteAsync("demo", """{ "Name": "demo-name" }""", cancellationToken);

        var changed = await administration.WriteAsync("demo", """{ "Name": "demo-name" }""", cancellationToken);

        await Assert.That(changed).IsEqualTo(0);
    }

    /// <summary>
    /// 验证非法文档按冻结错误码拒绝
    /// </summary>
    /// <param name="document">写入文档</param>
    /// <param name="expectedCode">期望错误码</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("[]", "configuration.invalid_request")]
    [Arguments("{ not json", "configuration.invalid_request")]
    [Arguments("""{ "": "value" }""", "configuration.invalid_key")]
    [Arguments("""{ "a:b": "value" }""", "configuration.invalid_key")]
    [Arguments("""{ "TokenSigningSecret": "changed" }""", "configuration.protected_key")]
    public async Task Write_InvalidDocument_Throws(string document, string expectedCode, CancellationToken cancellationToken)
    {
        var administration = new FurionPluginConfigurationAdministration(BuildRoot());

        var exception = (await Assert.That(() => administration.WriteAsync("demo", document, cancellationToken)).ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo(expectedCode);
    }

    /// <summary>
    /// 验证文档超长与嵌套过深按非法请求拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_OversizedOrDeepDocument_Throws(CancellationToken cancellationToken)
    {
        var administration = new FurionPluginConfigurationAdministration(BuildRoot());
        var oversized = new string('a', FurionDefaults.MaxPluginConfigurationDocumentLength + 1);
        var deep = string.Concat(Enumerable.Repeat("{\"a\":", FurionDefaults.MaxPluginConfigurationDepth + 2)) + "1" +
            string.Concat(Enumerable.Repeat("}", FurionDefaults.MaxPluginConfigurationDepth + 2));

        await Assert.That(() => administration.WriteAsync("demo", oversized, cancellationToken)).ThrowsExactly<FurionConfigurationException>();
        await Assert.That(() => administration.WriteAsync("demo", deep, cancellationToken)).ThrowsExactly<FurionConfigurationException>();
    }

    /// <summary>
    /// 验证未挂载配置源时读取仍可用而写入按冻结码失败
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Unavailable_ReadStillWorksAndWriteThrows(CancellationToken cancellationToken)
    {
        var administration = new FurionPluginConfigurationAdministration(new ConfigurationBuilder().Build());

        await Assert.That(administration.IsAvailable).IsFalse();
        var document = await administration.ReadAsync("demo", cancellationToken);
        await Assert.That(document.SecretKeys).IsEmpty();
        var exception = (await Assert.That(() => administration.WriteAsync("demo", "{}", cancellationToken)).ThrowsExactly<FurionConfigurationException>())!;
        await Assert.That(exception.Code).IsEqualTo("configuration.unavailable");
    }

    /// <summary>
    /// 验证空标识与空文档按参数错误拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InvalidArguments_Throw(CancellationToken cancellationToken)
    {
        var administration = new FurionPluginConfigurationAdministration(BuildRoot());

        await Assert.That(() => administration.ReadAsync(" ", cancellationToken)).ThrowsExactly<ArgumentException>();
        await Assert.That(() => administration.WriteAsync("demo", " ", cancellationToken)).ThrowsExactly<ArgumentException>();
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
            ["Furion:Plugins:demo:Smtp:Host"] = "smtp.example.com",
            ["Furion:Plugins:demo:TokenSigningSecret"] = "super-secret"
        });
        builder.AddFurionConfiguration();
        return builder.Build();
    }
}
