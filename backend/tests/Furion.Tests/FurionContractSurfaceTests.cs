// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;

namespace Furion.Tests;

/// <summary>
/// 契约程序集公开面归属的回归测试
/// </summary>
/// <remarks>
/// 宿主配置选项只能住在宿主契约包里，插件唯一依赖的契约包不得承载它们。
/// 已被删除的平行类型必须彻底消失，不能留在任何程序集里。
/// </remarks>
public sealed class FurionContractSurfaceTests
{
    /// <summary>
    /// 验证宿主配置选项住在插件唯一依赖的契约包里
    /// </summary>
    /// <remarks>
    /// 平台模块经模块上下文读取这些选项，模块上下文本身在契约包里，因此选项必须与它同包。
    /// </remarks>
    [Test]
    public async Task FurionOptions_Family_Lives_In_Abstractions()
    {
        await Assert.That(typeof(FurionOptions).Assembly.GetName().Name).IsEqualTo("Furion.Abstractions");
        await Assert.That(typeof(FurionPluginHostOptions).Assembly.GetName().Name).IsEqualTo("Furion.Abstractions");
        await Assert.That(typeof(FurionModuleOptions).Assembly.GetName().Name).IsEqualTo("Furion.Abstractions");
        await Assert.That(typeof(FurionControllerOptions).Assembly.GetName().Name).IsEqualTo("Furion.Abstractions");
    }

    /// <summary>
    /// 验证插件选项包装标记已被删除
    /// </summary>
    [Test]
    public async Task IFurionPluginOptions_Is_Removed()
    {
        var found = AppDomain.CurrentDomain.GetAssemblies()
            .SelectMany(static assembly => SafeTypeNames(assembly, fullName: false))
            .Where(static name => name == "IFurionPluginOptions")
            .ToArray();

        await Assert.That(found).IsEmpty();
    }

    /// <summary>
    /// 验证事件级别镜像枚举已被删除
    /// </summary>
    [Test]
    public async Task FurionEventLevel_Is_Removed()
    {
        var removed = new[] { "Furion.Events.Records.FurionEventLevel", "Furion.Events.Records.FurionEventLevelAttribute" };
        var found = AppDomain.CurrentDomain.GetAssemblies()
            .SelectMany(static assembly => SafeTypeNames(assembly, fullName: true))
            .Where(name => Array.IndexOf(removed, name) >= 0)
            .ToArray();

        await Assert.That(found).IsEmpty();
    }

    /// <summary>
    /// 验证认证授权只属于本次请求，不泄露到调用之外
    /// </summary>
    /// <remarks>
    /// 授权按请求作用域登记，作用域结束后即便捕获实例也读不到激活状态。
    /// </remarks>
    [Test]
    public async Task FurionAuthenticationGrant_IsInactiveOutsideAuthenticationCall()
    {
        using var host = TestHelpers.CreateApp();
        using var requestScope = host.App.Services.CreateScope();
        var accessor = requestScope.ServiceProvider.GetRequiredService<FurionAuthenticationGrantAccessor>();
        var readOnly = requestScope.ServiceProvider.GetRequiredService<IFurionAuthenticationGrantAccessor>();

        await Assert.That(readOnly).IsSameReferenceAs(accessor);
        await Assert.That(readOnly.IsActive).IsFalse();

        using (accessor.Begin())
        {
            await Assert.That(readOnly.IsActive).IsTrue();
        }

        await Assert.That(readOnly.IsActive).IsFalse();
    }

    /// <summary>
    /// 安全枚举程序集类型名，跳过加载失败与正在卸载的条目
    /// </summary>
    /// <remarks>
    /// 被扫描的程序集里可能含只在特定宿主上可加载的开放泛型，反射枚举会抛类型加载异常。
    /// 可回收装载上下文的类型在上下文卸载后可成为失效对象，读名称会抛异常，这类类型直接跳过。
    /// </remarks>
    /// <param name="assembly">目标程序集</param>
    /// <param name="fullName">是否返回类型全名，否则返回短名</param>
    /// <returns>能安全读取的类型名</returns>
    private static IEnumerable<string> SafeTypeNames(Assembly assembly, bool fullName)
    {
        Type[] types;
        try
        {
            types = assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            types = exception.Types.Where(static type => type is not null).ToArray()!;
        }
        catch (Exception)
        {
            return [];
        }

        var names = new List<string>(types.Length);
        foreach (var type in types)
        {
            try
            {
                var name = fullName ? type.FullName : type.Name;
                names.Add(name ?? string.Empty);
            }
            catch (Exception)
            {
            }
        }

        return names;
    }
}
