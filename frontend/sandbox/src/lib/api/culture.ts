/** 当前界面语言 */
let requestCulture: string | null = null;

/** 设置当前界面语言 */
export function setRequestCulture(locale: string | null): void {
  requestCulture = locale;
}

/** 读取当前界面语言 */
export function getRequestCulture(): string | null {
  return requestCulture;
}
