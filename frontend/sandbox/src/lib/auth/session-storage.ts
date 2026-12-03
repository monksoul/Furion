/**
 * 会话字段的本地存储读写
 *
 * 本地存储不可用时返回 null，不抛错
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
 * 读取会话存储字段
 *
 * @param key 存储键
 * @returns 存储值；不可用或不存在时为 null
 */
export function readSessionStorage(key: string): string | null {
  if (typeof window === 'undefined') return null;
  try {
    return window.sessionStorage.getItem(key);
  } catch {
    return null;
  }
}

/**
 * 写入会话字段
 *
 * @param key 存储键
 * @param value 要保存的值；null 删除该键
 */
export function writeStorage(key: string, value: string | null): void {
  if (typeof window === 'undefined') return;
  try {
    if (value === null) window.localStorage.removeItem(key);
    else window.localStorage.setItem(key, value);
  } catch {
    // 本地存储被禁用时只保留内存令牌
  }
}

/**
 * 写入会话存储字段
 *
 * @param key 存储键
 * @param value 要保存的值；null 删除该键
 */
export function writeSessionStorage(key: string, value: string | null): void {
  if (typeof window === 'undefined') return;
  try {
    if (value === null) window.sessionStorage.removeItem(key);
    else window.sessionStorage.setItem(key, value);
  } catch {
    // 会话存储被禁用时只保留内存令牌
  }
}
