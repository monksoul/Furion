/**
 * 当前界面语言
 *
 * 插件清单的展示名称与描述由宿主按请求语言本地化；浏览器禁止脚本设置
 * `Accept-Language`，控制台改用后端支持的 `culture` 查询参数显式传入。
 */
let requestCulture: string | null = null;

/**
 * 设置当前界面语言
 *
 * 由应用运行时在渲染前调用；切换语言为整页导航，不做响应式订阅。
 *
 * @param locale 当前界面语言，如 zh-CN、en；传 null 可清除（测试复位用）
 */
export function setRequestCulture(locale: string | null): void {
  requestCulture = locale;
}

/**
 * 读取当前界面语言
 *
 * @returns 当前语言；尚未初始化时为 null，此时宿主按请求头回退
 */
export function getRequestCulture(): string | null {
  return requestCulture;
}
