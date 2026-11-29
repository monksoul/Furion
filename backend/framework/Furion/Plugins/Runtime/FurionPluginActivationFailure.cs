// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件激活失败时的装载上下文信息
/// </summary>
/// <remarks>
/// 装载上下文推迟卸载时保留到宿主重启。
/// </remarks>
/// <param name="LoadContextReference">失败激活的装载上下文弱引用</param>
/// <param name="UnloadDeferred">是否已推迟卸载装载上下文</param>
internal sealed record FurionPluginActivationFailure(WeakReference<AssemblyLoadContext> LoadContextReference, bool UnloadDeferred);
