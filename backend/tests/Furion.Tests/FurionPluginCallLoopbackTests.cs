// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http.Features;

namespace Furion.Tests;

/// <summary>
/// 插件互调基址回环选择测试
/// </summary>
/// <remarks>
/// 覆盖通配符、双栈、仅 HTTPS 与显式回环绑定下的基址解析。
/// </remarks>
public sealed class FurionPluginCallLoopbackTests
{
    /// <summary>
    /// 回环主机名别名与 IP 均由统一判定识别
    /// </summary>
    [Test]
    public async Task IsLoopbackHost_RecognizesAliases()
    {
        await Assert.That(FurionLoopbackAddress.IsLoopbackHost("localhost")).IsTrue();
        await Assert.That(FurionLoopbackAddress.IsLoopbackHost("127.0.0.1")).IsTrue();
        await Assert.That(FurionLoopbackAddress.IsLoopbackHost("example.com")).IsFalse();
        await Assert.That(FurionLoopbackAddress.IsLoopbackHost(null)).IsFalse();
    }

    /// <summary>
    /// 验证通配符监听归一为回环地址
    /// </summary>
    /// <param name="address">宿主监听地址</param>
    /// <param name="expected">解析出的基址</param>
    [Test]
    [Arguments("http://*:5000", "http://127.0.0.1:5000")]
    [Arguments("http://+:5000", "http://127.0.0.1:5000")]
    [Arguments("http://0.0.0.0:5000", "http://127.0.0.1:5000")]
    [Arguments("http://[::]:5000", "http://127.0.0.1:5000")]
    public async Task WildcardHttp_MapsToLoopback(string address, string expected)
    {
        var server = BuildServer([address]);

        await Assert.That(FurionPluginEndpointClientFactory.ResolveBaseUrl(server, "http://configured")).IsEqualTo(expected);
    }

    /// <summary>
    /// 验证显式回环 http 绑定原样采用
    /// </summary>
    [Test]
    public async Task ExplicitLoopbackHttp_UsedAsIs()
    {
        var server = BuildServer(["http://127.0.0.1:5000"]);

        await Assert.That(FurionPluginEndpointClientFactory.ResolveBaseUrl(server, "http://configured")).IsEqualTo("http://127.0.0.1:5000");
    }

    /// <summary>
    /// 验证双栈回环绑定仍取回环地址
    /// </summary>
    [Test]
    public async Task DualStack_PrefersLoopback()
    {
        var server = BuildServer(["http://[::1]:5000", "http://127.0.0.1:5000"]);

        var result = FurionPluginEndpointClientFactory.ResolveBaseUrl(server, "http://configured");

        await Assert.That(result is "http://[::1]:5000" or "http://127.0.0.1:5000" or "http://localhost:5000").IsTrue();
    }

    /// <summary>
    /// 验证仅 HTTPS 监听时回落配置基址
    /// </summary>
    [Test]
    public async Task HttpsOnly_FallsBackToConfigured()
    {
        var server = BuildServer(["https://localhost:5001", "https://[::1]:5001"]);

        await Assert.That(FurionPluginEndpointClientFactory.ResolveBaseUrl(server, "http://configured")).IsEqualTo("http://configured");
    }

    /// <summary>
    /// 建带地址特征的服务器替身
    /// </summary>
    /// <param name="addresses">监听地址清单</param>
    /// <returns>服务器替身</returns>
    private static FakeServer BuildServer(string[] addresses)
    {
        var features = new FeatureCollection();
        var addressesFeature = new ServerAddressesFeature();
        foreach (var address in addresses)
        {
            addressesFeature.Addresses.Add(address);
        }

        features.Set<IServerAddressesFeature>(addressesFeature);
        return new FakeServer(features);
    }

    /// <summary>
    /// 测试用 ASP.NET Core 服务器替身
    /// </summary>
    /// <remarks>
    /// StartAsync 与 StopAsync 直接完成，只挂地址特征供基址解析读取。
    /// </remarks>
    /// <param name="features">地址特征集合</param>
    private sealed class FakeServer(IFeatureCollection features) : IServer
    {
        /// <inheritdoc />
        public IFeatureCollection Features { get; } = features;

        /// <inheritdoc />
        public void Dispose()
        {
        }

        /// <inheritdoc />
        public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken) where TContext : notnull => Task.CompletedTask;

        /// <inheritdoc />
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
