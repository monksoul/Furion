// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 模块无参构造委托的缓存
/// </summary>
/// <remarks>
/// 调用方必须在装配结束后调用 <see cref="Release" />。
/// </remarks>
internal sealed class FurionModuleConstructorCache
{
    /// <summary>
    /// 模块类型到无参构造委托的缓存
    /// </summary>
    private readonly Dictionary<Type, Func<IFurionModule>> _factories = [];

    /// <summary>
    /// 创建模块实例
    /// </summary>
    /// <param name="moduleType">模块实现类型</param>
    /// <returns>模块实例</returns>
    /// <exception cref="FurionModuleException">无参构造器缺失或构造抛异常时抛出</exception>
    public IFurionModule Create(Type moduleType)
    {
        if (!_factories.TryGetValue(moduleType, out var factory))
        {
            var constructor = moduleType.GetConstructor(Type.EmptyTypes) ?? throw FurionModuleException.ConstructorMissing(moduleType.FullName!);
            factory = Expression.Lambda<Func<IFurionModule>>(Expression.New(constructor)).Compile();
            _factories[moduleType] = factory;
        }

        try
        {
            return factory();
        }
        catch (Exception exception)
        {
            throw FurionModuleException.Failed(moduleType.FullName!, nameof(FurionModuleConstructorCache), exception);
        }
    }

    /// <summary>
    /// 释放构造委托缓存
    /// </summary>
    public void Release() => _factories.Clear();
}
