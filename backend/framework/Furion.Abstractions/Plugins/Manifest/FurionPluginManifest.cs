// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.ExternalProcess;
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Furion.Plugins.Manifest;

/// <summary>
/// 插件清单
/// </summary>
/// <remarks>
/// 对应插件包根目录的 furion-plugin.json 文件。
/// 声明插件身份、依赖、端点与前端资源。
/// 根级与端点、进程、签名段的未知字段一律拒绝，其余嵌套段保持宽容。
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class FurionPluginManifest
{
    /// <summary>
    /// 清单结构声明地址
    /// </summary>
    /// <remarks>
    /// 只在开发期给编辑器和校验工具读，打包与安装期忽略。
    /// </remarks>
    [JsonPropertyName("$schema")]
    public string? Schema { get; init; }

    /// <summary>
    /// 插件唯一标识
    /// </summary>
    /// <remarks>
    /// 由小写字母、数字与连字符组成。
    /// 不能与框架保留的路由段重名。
    /// </remarks>
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    /// <summary>
    /// 展示名称
    /// </summary>
    /// <remarks>
    /// 显示在插件市场与管理界面，不能为空。
    /// </remarks>
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    /// <summary>
    /// 插件版本
    /// </summary>
    /// <remarks>
    /// 语义化版本，形如 1.0.0。
    /// </remarks>
    [JsonPropertyName("version")]
    public required string Version { get; init; }

    /// <summary>
    /// 目标 Furion 大版本
    /// </summary>
    /// <remarks>
    /// 打包时自动写入，不要手写。
    /// 形如 6 或 6.0，高于宿主大版本时拒绝安装。
    /// 留空表示未声明，不做比对。
    /// </remarks>
    [JsonPropertyName("targetFurionVersion")]
    public string? TargetFurionVersion { get; init; }

    /// <summary>
    /// 包内容 SHA-256 摘要
    /// </summary>
    /// <remarks>
    /// 包内除清单外全部文件的摘要。
    /// 安装时重算并与签名清单比对，文件被替换时验签失败。
    /// 未签名包可为空。
    /// </remarks>
    [JsonPropertyName("packageSha256")]
    public string? PackageSha256 { get; init; }

    /// <summary>
    /// 功能描述
    /// </summary>
    /// <remarks>
    /// 可为空。
    /// </remarks>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>
    /// 作者
    /// </summary>
    /// <remarks>
    /// 填个人，所属组织写在 <see cref="Company" />。
    /// </remarks>
    [JsonPropertyName("author")]
    public string? Author { get; init; }

    /// <summary>
    /// 所属公司
    /// </summary>
    /// <remarks>
    /// 填组织，与作者分开，市场页分别展示。
    /// </remarks>
    [JsonPropertyName("company")]
    public string? Company { get; init; }

    /// <summary>
    /// 联系方式
    /// </summary>
    /// <remarks>
    /// 可选，邮箱与网址至少填一个。
    /// </remarks>
    [JsonPropertyName("contact")]
    public FurionPluginContact? Contact { get; init; }

    /// <summary>
    /// 许可证标识
    /// </summary>
    /// <remarks>
    /// SPDX 标识，即开源许可证的标准短名。
    /// 开源插件如 MIT、Apache-2.0，闭源插件填 UNLICENSED。
    /// </remarks>
    [JsonPropertyName("license")]
    public string? License { get; init; }

    /// <summary>
    /// 源码仓库地址
    /// </summary>
    /// <remarks>
    /// 开源插件指向源码仓库，必须是绝对的 HTTP 或 HTTPS 地址。
    /// 闭源插件留空。
    /// </remarks>
    [JsonPropertyName("repository")]
    public string? Repository { get; init; }

    /// <summary>
    /// 项目主页
    /// </summary>
    /// <remarks>
    /// 必须是绝对的 HTTP 或 HTTPS 地址。
    /// 可为空。
    /// </remarks>
    [JsonPropertyName("homepage")]
    public string? Homepage { get; init; }

    /// <summary>
    /// 图标路径
    /// </summary>
    /// <remarks>
    /// 相对插件安装目录的路径，如 assets/icon.svg。
    /// 图标随插件包分发，不接受互联网地址。
    /// 可为空。
    /// </remarks>
    [JsonPropertyName("icon")]
    public string? Icon { get; init; }

    /// <summary>
    /// 依赖声明
    /// </summary>
    /// <remarks>
    /// 默认空列表，元素可以是字符串或对象形态。
    /// 字符串形态如 furion-sqlite>=1.0.0。
    /// 对象形态含标识、版本与选项字段，选项是使用方给提供者的参数。
    /// </remarks>
    [JsonPropertyName("dependencies")]
    [JsonConverter(typeof(FurionPluginDependencyJsonConverter))]
    public IReadOnlyList<FurionPluginDependency> Dependencies { get; init; } = [];

    /// <summary>
    /// 随包 NuGet 依赖清单
    /// </summary>
    /// <remarks>
    /// 打包时自动写入，不要手写，默认空。
    /// 键是包标识，值是精确版本，如 Newtonsoft.Json 对应 13.0.3。
    /// 只表示随包携带，不表示宿主依赖。
    /// </remarks>
    [JsonPropertyName("nugetPackages")]
    public IReadOnlyDictionary<string, string> NuGetPackages { get; init; } = ReadOnlyDictionary<string, string>.Empty;

    /// <summary>
    /// 入口程序集文件名
    /// </summary>
    /// <remarks>
    /// 进程内插件的入口程序集文件名，含扩展名，相对安装目录。
    /// 多目标包相对 lib/{目标框架}/ 层。
    /// 进程内插件留空时安装拒绝，进程型与纯前端型插件必须留空。
    /// </remarks>
    [JsonPropertyName("entry")]
    public string? Entry { get; init; }

    /// <summary>
    /// 插件形态
    /// </summary>
    /// <remarks>
    /// 默认进程内插件。
    /// 纯前端型没有入口程序集与运行时实例，进程型由非空的进程段承载。
    /// </remarks>
    [JsonPropertyName("shape")]
    public FurionPluginShape Shape { get; init; } = FurionPluginShape.InProcess;

    /// <summary>
    /// 是否系统级插件
    /// </summary>
    /// <remarks>
    /// 默认假。
    /// 系统级插件卸载或禁用时需要二次确认。
    /// 只有受信来源且标识以 furion- 开头的官方插件可以声明为真，第三方自报一律拒绝。
    /// </remarks>
    [JsonPropertyName("system")]
    public bool IsSystem { get; init; }

    /// <summary>
    /// 公开端点
    /// </summary>
    /// <remarks>
    /// 插件对外可调用的地址清单，默认空列表。
    /// 只有进程内插件可以声明。
    /// </remarks>
    [JsonPropertyName("endpoints")]
    public IReadOnlyList<FurionPluginEndpoint> Endpoints { get; init; } = [];

    /// <summary>
    /// 前端资源
    /// </summary>
    /// <remarks>
    /// 纯前端插件必须声明。
    /// 非进程型插件挂到宿主根地址或管理控制台时必须声明。
    /// </remarks>
    [JsonPropertyName("frontend")]
    public FurionPluginFrontend? Frontend { get; init; }

    /// <summary>
    /// 插件根地址默认落点
    /// </summary>
    /// <remarks>
    /// 插件内相对路径，可写 <c>/monitor</c> 或 <c>monitor</c>，只对 <c>plugin</c> 槽生效。
    /// 声明后根地址 302 到该路径。
    /// 目标解析不出来时插件启用失败，启用后消失时根地址回答 404。
    /// </remarks>
    [JsonPropertyName("home")]
    public string? Home { get; init; }

    /// <summary>
    /// 路由挂载位置
    /// </summary>
    /// <remarks>
    /// 决定本插件全部路由挂在哪一层地址，默认插件自有前缀。
    /// 取 <c>root</c> 或 <c>admin</c> 时，非进程型插件必须声明 <c>frontend</c>。
    /// 这两个槽位各自全局最多一个插件占用，进程型插件由进程提供页面与静态资源。
    /// </remarks>
    [JsonPropertyName("mountAt")]
    public FurionPluginMountSlot MountAt { get; init; } = FurionPluginMountSlot.Plugin;

    /// <summary>
    /// 作者签名
    /// </summary>
    /// <remarks>
    /// 签名覆盖清单关键字段、包内容摘要与入口程序集摘要。
    /// 为空即未签名，能否安装由宿主信任策略决定。
    /// </remarks>
    [JsonPropertyName("signature")]
    public FurionPluginSignature? Signature { get; init; }

    /// <summary>
    /// 商业许可策略
    /// </summary>
    /// <remarks>
    /// <c>required</c> 为真时是付费插件，激活时校验官方市场签发的宿主绑定许可。
    /// 不声明或 <c>required</c> 为假时是免费插件。
    /// 声明本字段时必须声明 <see cref="License" />。
    /// </remarks>
    [JsonPropertyName("licensing")]
    public FurionPluginLicensing? Licensing { get; init; }

    /// <summary>
    /// 共享契约程序集
    /// </summary>
    /// <remarks>
    /// 默认空列表，元素是本插件自带的契约程序集简单名，如 Furion.X.Contracts。
    /// 契约程序集即插件与宿主都依赖、版本必须一致的接口程序集。
    /// 同名契约程序集在宿主内全局只装载一份，随进程驻留不卸载。
    /// </remarks>
    [JsonPropertyName("sharedContracts")]
    public IReadOnlyList<string> SharedContracts { get; init; } = [];

    /// <summary>
    /// 宿主提供程序集
    /// </summary>
    /// <remarks>
    /// 默认空列表，元素是宿主提供且插件包不携带的程序集简单名。
    /// 打包时剔除同名 dll、pdb、xml 与卫星资源文件，装载时按宿主副本解析。
    /// 仅进程内插件可声明，不能与共享契约或入口程序集重名。
    /// </remarks>
    [JsonPropertyName("hostAssemblies")]
    public IReadOnlyList<string> HostAssemblies { get; init; } = [];

    /// <summary>
    /// 管理面契约类型全名清单
    /// </summary>
    /// <remarks>
    /// 默认空列表，只写类型全名，如 Furion.Identity.IFurionAuthAuditStore。
    /// 本插件对外提供、只允许管理控制台槽位与插件自身解析的契约类型。
    /// 其他插件解析这些类型时按未注册处理。
    /// </remarks>
    [JsonPropertyName("administrationContracts")]
    public IReadOnlyList<string> AdministrationContracts { get; init; } = [];

    /// <summary>
    /// 目标框架清单
    /// </summary>
    /// <remarks>
    /// 默认空列表，多目标包声明的目标框架目录名，如 net11.0、netstandard2.1。
    /// 目录与包内 lib/{目标框架}/ 布局一一对应。
    /// 单目标包可以平铺在包根并留空，装载时按宿主框架择一。
    /// </remarks>
    [JsonPropertyName("targetFrameworks")]
    public IReadOnlyList<string> TargetFrameworks { get; init; } = [];

    /// <summary>
    /// 进程型插件启动声明
    /// </summary>
    /// <remarks>
    /// 非空即进程型插件，插件作为独立应用由子进程启动。
    /// 不能同时声明入口程序集、端点与前端资源。
    /// 健康探针检查成功后才算激活。
    /// </remarks>
    [JsonPropertyName("process")]
    public FurionPluginProcess? Process { get; init; }

    /// <summary>
    /// 随包固化的扩展元数据
    /// </summary>
    /// <remarks>
    /// 键必须是带点的命名空间名，如 com.acme.category。
    /// 值是任意 JSON，条目数与单个值大小都有上限，解析结果只读。
    /// 运行时可变配置用插件配置，不写在这里。
    /// </remarks>
    [JsonPropertyName("extensions")]
    public IReadOnlyDictionary<string, JsonElement>? Extensions { get; init; }

    /// <summary>
    /// 插件标签
    /// </summary>
    /// <remarks>
    /// 默认空列表，供搜索与分类使用。
    /// 元素不得为空白，首尾不得带空白，忽略大小写不得重复。
    /// 条目数与单个标签长度都有上限。
    /// </remarks>
    [JsonPropertyName("tags")]
    public IReadOnlyList<string> Tags { get; init; } = [];
}
