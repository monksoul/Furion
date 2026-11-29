/**
 * 会话字段的本地存储读写
 *
 * 刷新令牌存在本地存储，多个标签页与窗口共用同一份登录会话；
 * 本地存储不可用时退回内存态，不抛错。
 */

/**
 * 读取会话字段
 *
 * @param key 存储键
 * @returns 存储值；不可用或不存在时为 null
 */
export function readStorage(key: string): string | null {
  if (typeof window === 'undefined') return null;
  try {
    return window.localStorage.getItem(key);
  } catch {
    return null;
  }
}

/**
 * 写入会话字段
 *
 * @param key 存储键
 * @param value 要保存的值；null 表示删除
 */
export function writeStorage(key: string, value: string | null): void {
  if (typeof window === 'undefined') return;
  try {
    if (value === null) window.localStorage.removeItem(key);
    else window.localStorage.setItem(key, value);
  } catch {
    // 本地存储被禁用时只保留内存令牌，本页仍可继续使用。
  }
}
