// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json.Serialization;

namespace Furion.Plugins.Manifest;

/// <summary>
/// 插件路由挂载位置
/// </summary>
/// <remarks>
/// 决定插件全部路由挂在哪一层地址。
/// 对控制器、API、静态资产、重定向与链接都生效。
/// </remarks>
[JsonConverter(typeof(JsonStringEnumConverter<FurionPluginMountSlot>))]
public enum FurionPluginMountSlot
{
    /// <summary>
    /// 未设置或旧数据无法识别
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 插件自有前缀
    /// </summary>
    /// <remarks>
    /// 路由挂在插件自己的地址下，默认取值。
    /// </remarks>
    [JsonStringEnumMemberName("plugin")]
    Plugin = 1,

    /// <summary>
    /// 宿主根地址
    /// </summary>
    /// <remarks>
    /// 路由直接占用宿主根地址。
    /// 全局最多一个插件占用。
    /// 非进程型插件必须声明 <c>frontend</c>。
    /// </remarks>
    [JsonStringEnumMemberName("root")]
    Root = 2,

    /// <summary>
    /// 管理控制台槽位
    /// </summary>
    /// <remarks>
    /// 路由占用管理控制台地址且不带插件标识。
    /// 全局最多一个插件占用。
    /// 非进程型插件必须声明 <c>frontend</c>。
    /// </remarks>
    [JsonStringEnumMemberName("admin")]
    Admin = 3,

    /// <summary>
    /// 固定进程子路径
    /// </summary>
    /// <remarks>
    /// 进程型插件挂在宿主保留的固定路径下。
    /// 路径为 {路由前缀}/-/{插件标识}，与普通插件共用统一前缀，只多一个保留段。
    /// 只允许进程型插件使用。
    /// </remarks>
    [JsonStringEnumMemberName("fixed")]
    Fixed = 4,
}
