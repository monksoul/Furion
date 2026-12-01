// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Options;

namespace Furion.Tests;

/// <summary>
/// 冻结选项视图测试
/// </summary>
/// <remarks>
/// 冻结值不会变化，变更订阅仍按原生 <see cref="IOptionsMonitor{T}" /> 契约返回可释放对象。
/// </remarks>
public sealed class FurionFrozenOptionsTests
{
    /// <summary>
    /// 验证变更订阅返回可释放对象
    /// </summary>
    [Test]
    public async Task OnChange_ReturnsDisposable()
    {
        var options = new FurionFrozenOptions<FurionOptions>(new FurionOptions());

        using var subscription = options.OnChange(static (_, _) => { });

        await Assert.That(subscription).IsNotNull();
        subscription.Dispose();
    }

    /// <summary>
    /// 验证快照视图注册为作用域生命周期
    /// </summary>
    [Test]
    public async Task Snapshot_IsScoped()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = directory, EnvironmentName = "Test" });
            builder.AddFurion();

            var descriptor = (await Assert.That(builder.Services).HasSingleItem(static service => service.ServiceType == typeof(IOptionsSnapshot<FurionOptions>)))!;

            await Assert.That(descriptor.Lifetime).IsEqualTo(ServiceLifetime.Scoped);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证三种原生视图读到同一冻结实例
    /// </summary>
    [Test]
    public async Task Views_ReturnSameInstance()
    {
        var value = new FurionOptions();
        var options = new FurionFrozenOptions<FurionOptions>(value);

        await Assert.That(options.Value).IsSameReferenceAs(value);
        await Assert.That(options.CurrentValue).IsSameReferenceAs(value);
        await Assert.That(options.Get("named")).IsSameReferenceAs(value);
    }
}
