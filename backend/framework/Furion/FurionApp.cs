// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion;

/// <summary>
/// Furion 插件大脑的一行式启动入口
/// </summary>
/// <remarks>
/// 宿主构建、插件装配与停机沿用 ASP.NET Core 原生管线。
/// 需要自定义宿主构建时改用 <c>AddFurion</c> 与 <c>UseFurion</c> 两步装配。
/// </remarks>
public static class FurionApp
{
    /// <summary>
    /// 一行启动插件大脑
    /// </summary>
    /// <remarks>
    /// 使用默认宿主构建选项与默认大脑配置。
    /// </remarks>
    /// <exception cref="ArgumentException">路由前缀或选项取值非法时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">分组选项取值非法时抛出</exception>
    [RequiresAssemblyFiles("Furion loads plugin assemblies from disk at runtime; single-file deployment is not supported.")]
    [RequiresDynamicCode("Furion instantiates plugins through reflection and expression trees; Native AOT is not supported.")]
    public static void Run() => Run(new WebApplicationOptions(), null, default);

    /// <summary>
    /// 以大脑配置与停机令牌启动插件大脑
    /// </summary>
    /// <param name="configure">大脑配置，空表示不额外配置</param>
    /// <param name="cancellationToken">取消令牌，触发后宿主优雅停机</param>
    /// <exception cref="ArgumentException">路由前缀或选项取值非法时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">分组选项取值非法时抛出</exception>
    [RequiresAssemblyFiles("Furion loads plugin assemblies from disk at runtime; single-file deployment is not supported.")]
    [RequiresDynamicCode("Furion instantiates plugins through reflection and expression trees; Native AOT is not supported.")]
    [SuppressMessage("ApiDesign", "RS0026:Do not add multiple overloads with optional parameters", Justification = "FurionApp.Run is the host entry point; configure and the cancellation token stay optional for one-line startup, and the signature stays stable.")]
    public static void Run(Action<FurionOptions>? configure, CancellationToken cancellationToken = default) =>
        Run(new WebApplicationOptions(), configure, cancellationToken);

    /// <summary>
    /// 按宿主构建选项与大脑配置启动插件大脑
    /// </summary>
    /// <param name="options">宿主构建选项</param>
    /// <param name="configure">大脑配置，空表示不额外配置</param>
    /// <param name="cancellationToken">取消令牌，触发后宿主优雅停机</param>
    /// <exception cref="ArgumentNullException">宿主构建选项为空时抛出</exception>
    /// <exception cref="ArgumentException">路由前缀或选项取值非法时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">分组选项取值非法时抛出</exception>
    [RequiresAssemblyFiles("Furion loads plugin assemblies from disk at runtime; single-file deployment is not supported.")]
    [RequiresDynamicCode("Furion instantiates plugins through reflection and expression trees; Native AOT is not supported.")]
    [SuppressMessage("ApiDesign", "RS0026:Do not add multiple overloads with optional parameters", Justification = "FurionApp.Run is the host entry point; configure and the cancellation token stay optional for one-line startup, and the signature stays stable.")]
    public static void Run(WebApplicationOptions options, Action<FurionOptions>? configure = null, CancellationToken cancellationToken = default)
    {
        var app = CreateApp(options, configure);
        RunHost(app, cancellationToken);
    }

    /// <summary>
    /// 创建并装配大脑宿主
    /// </summary>
    /// <param name="options">宿主构建选项</param>
    /// <param name="configure">大脑配置，空表示不额外配置</param>
    /// <returns>已装配尚未启动的 Web 应用</returns>
    /// <exception cref="ArgumentNullException">宿主构建选项为空时抛出</exception>
    /// <exception cref="ArgumentException">路由前缀或选项取值非法时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">分组选项取值非法时抛出</exception>
    internal static WebApplication CreateApp(WebApplicationOptions options, Action<FurionOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        var builder = WebApplication.CreateBuilder(options);
        builder.Services.AddFurion(configure, new FurionModuleSeed(builder));
        var app = builder.Build();
        app.UseFurion();
        return app;
    }

    /// <summary>
    /// 阻塞运行宿主直到停机
    /// </summary>
    /// <param name="app">已装配的 Web 应用</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static void RunHost(WebApplication app, CancellationToken cancellationToken)
    {
        if (cancellationToken.CanBeCanceled)
        {
            app.RunAsync(cancellationToken).GetAwaiter().GetResult();
        }
        else
        {
            app.Run();
        }
    }
}
