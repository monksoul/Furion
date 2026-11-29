/**
 * 整页跳转
 *
 * 导航动作集中在这里，页面组件与单元测试都从同一处调用。
 *
 * @param target 站内绝对地址
 */
export function assignLocation(target: string): void {
  window.location.assign(target);
}

/**
 * 整页替换跳转
 *
 * 当前历史记录不保留；登录成功与会话恢复后回到目标页面。
 *
 * @param target 站内绝对地址
 */
export function replaceLocation(target: string): void {
  window.location.replace(target);
}
