// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Diagnostics.CodeAnalysis;

namespace Furion.Tests;

/// <summary>
/// 公开 API 形状测试
/// </summary>
/// <remarks>
/// 入口重载只保留三种形状，参数名属公开契约。
/// 多一个重载或少一个标准参数名都是契约漂移。
/// </remarks>
public sealed class FurionAppTests
{
    /// <summary>
    /// 验证大脑入口只保留三个公开重载
    /// </summary>
    [Test]
    public async Task RunOverloadCount_IsThree()
    {
        var overloads = typeof(FurionApp).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(static method => method.Name == nameof(FurionApp.Run))
            .ToArray();

        await Assert.That(overloads).Count().IsEqualTo(3);
        await Assert.That(overloads.Select(static method => method.GetParameters().Length).OrderBy(static count => count)).IsEquivalentTo([0, 2, 3], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证创建的应用可重复释放
    /// </summary>
    [Test]
    public async Task CreateApp_DisposeIsIdempotent()
    {
        var app = FurionApp.CreateApp(new WebApplicationOptions());
        var disposable = (IDisposable)app;
        disposable.Dispose();

        await Assert.That(() => disposable.Dispose()).ThrowsNothing();
    }

    /// <summary>
    /// 验证入口方法声明单文件与 AOT 不兼容
    /// </summary>
    [Test]
    public async Task EntryMethods_DeclareAotAndSingleFileIncompatibility()
    {
        var entryMethods = typeof(FurionApp).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(static method => method.Name == nameof(FurionApp.Run))
            .ToList();
        entryMethods.Add(typeof(FurionApplicationBuilderExtensions).GetMethod(nameof(FurionApplicationBuilderExtensions.UseFurion), BindingFlags.Public | BindingFlags.Static)!);

        foreach (var method in entryMethods)
        {
            await Assert.That(method.GetCustomAttribute<RequiresAssemblyFilesAttribute>()).IsNotNull().Because(method.Name);
            await Assert.That(method.GetCustomAttribute<RequiresDynamicCodeAttribute>()).IsNotNull().Because(method.Name);
        }
    }

    /// <summary>
    /// 验证仅传配置的入口重载取消令牌可选
    /// </summary>
    [Test]
    public async Task ConfigureOnlyOverload_HasOptionalCancellationToken()
    {
        var method = typeof(FurionApp).GetMethod(nameof(FurionApp.Run), [typeof(Action<FurionOptions>), typeof(CancellationToken)]);

        await Assert.That(method).IsNotNull();
        await Assert.That(method!.GetParameters()[1].HasDefaultValue).IsTrue()
            .Because("FurionApp.Run(options => ...) must compile without passing a cancellation token.");
    }

    /// <summary>
    /// 验证公开方法的取消令牌参数统一命名为 <c>cancellationToken</c>
    /// </summary>
    [Test]
    public async Task CancellationTokenParameters_UseStandardName()
    {
        var violations = new List<string>();
        foreach (var assembly in new[] { typeof(FurionApp).Assembly, typeof(FurionOptions).Assembly })
        {
            foreach (var type in assembly.GetExportedTypes())
            {
                foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                {
                    foreach (var parameter in method.GetParameters())
                    {
                        if (parameter.ParameterType == typeof(CancellationToken) &&
                            !string.Equals(parameter.Name, "cancellationToken", StringComparison.Ordinal))
                        {
                            violations.Add($"{type.FullName}.{method.Name}({parameter.Name})");
                        }
                    }
                }
            }
        }

        await Assert.That(violations).IsEmpty().Because(string.Join(Environment.NewLine, violations));
    }
}
