/** 整页跳转到指定地址 */
export function assignLocation(target: string): void {
  window.location.assign(target);
}

/** 整页替换跳转 */
export function replaceLocation(target: string): void {
  window.location.replace(target);
}
