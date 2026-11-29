// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 公开 API 形状测试，检查入口重载数量与取消令牌参数命名
/// </summary>
/// <remarks>
/// 入口重载只保留三种形状，参数名属公开契约。多一个重载或少一个标准参数名都是契约漂移。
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
    /// 验证公开方法的取消令牌参数统一命名为 cancellationToken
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
