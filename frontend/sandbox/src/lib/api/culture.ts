/**
 * 当前界面语言
 *
 * 后端按 `culture` 查询参数本地化插件清单的名称与描述
 */
let requestCulture: string | null = null;

/**
 * 设置当前界面语言
 *
 * @param locale 当前界面语言，如 zh-CN、en；传 null 清除
 */
export function setRequestCulture(locale: string | null): void {
  requestCulture = locale;
}

/**
 * 读取当前界面语言
 *
 * @returns 当前语言；未初始化时为 null，宿主按请求头回退
 */
export function getRequestCulture(): string | null {
  return requestCulture;
}
