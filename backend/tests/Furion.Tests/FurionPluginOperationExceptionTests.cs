// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 插件操作异常工厂的错误码测试
/// </summary>
/// <remarks>
/// 各工厂方法写入对应的冻结错误码与消息。
/// </remarks>
public sealed class FurionPluginOperationExceptionTests
{
    /// <summary>
    /// 验证操作异常不再暴露分类面
    /// </summary>
    /// <remarks>
    /// 分类属性与分类枚举随错误码方案收敛一并删除。
    /// 调用方只按错误码分支，不按分类分支。
    /// </remarks>
    [Test]
    public async Task OperationException_HasNoCategorySurface()
    {
        await Assert.That(typeof(FurionPluginOperationException).GetProperty("Category", BindingFlags.Public | BindingFlags.Instance)).IsNull();
        await Assert.That(typeof(FurionPluginOperationException).Assembly.GetType("Furion.Plugins.Registry.FurionPluginOperationCategory")).IsNull();
    }

    /// <summary>
    /// 验证卸载大脑工厂
    /// </summary>
    [Test]
    public async Task BrainNotRemovable_SetsCodeAndMessage()
    {
        var exception = FurionPluginOperationException.BrainNotRemovable();

        await Assert.That(exception.Code).IsEqualTo("plugin.furion_not_removable");
        await Assert.That(exception.Message).Contains("brain");
    }

    /// <summary>
    /// 验证保留标识工厂
    /// </summary>
    [Test]
    public async Task IdReserved_SetsCodeAndMessage()
    {
        var exception = FurionPluginOperationException.IdReserved();

        await Assert.That(exception.Code).IsEqualTo("plugin.id_reserved");
        await Assert.That(exception.Message).Contains("furion");
    }

    /// <summary>
    /// 验证官方命名空间前缀工厂
    /// </summary>
    [Test]
    public async Task IdReservedPrefix_SetsCodeAndMessage()
    {
        var exception = FurionPluginOperationException.IdReservedPrefix("furion-demo");

        await Assert.That(exception.Code).IsEqualTo("plugin.id_reserved");
        await Assert.That(exception.Message).Contains("furion-demo");
    }

    /// <summary>
    /// 验证特权挂载槽位保留工厂
    /// </summary>
    [Test]
    public async Task IdReservedMountSlot_SetsCodeAndMessage()
    {
        var exception = FurionPluginOperationException.IdReservedMountSlot("demo", FurionPluginMountSlot.Root);

        await Assert.That(exception.Code).IsEqualTo("plugin.id_reserved");
        await Assert.That(exception.Message).Contains("root");
    }

    /// <summary>
    /// 验证完整性违规工厂
    /// </summary>
    [Test]
    public async Task IntegrityViolated_SetsCodeAndMessage()
    {
        var exception = FurionPluginOperationException.IntegrityViolated("demo", "demo.dll");

        await Assert.That(exception.Code).IsEqualTo("plugin.integrity_violated");
        await Assert.That(exception.Message).Contains("demo.dll");
    }

    /// <summary>
    /// 验证看门狗超时工厂
    /// </summary>
    [Test]
    public async Task WatchdogTimeout_SetsCodeAndMessage()
    {
        var exception = FurionPluginOperationException.WatchdogTimeout("demo", FurionDefaults.WatchdogStartupPhase, TimeSpan.FromSeconds(30));

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.WatchdogTimeoutCode);
        await Assert.That(exception.Message).Contains("demo");
        await Assert.That(exception.Message).Contains("startup");
    }
}
