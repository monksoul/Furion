/** 记住的登录用户名 */

const REMEMBERED_USERNAME_KEY = 'furion.sandbox.remembered-username';

/** 读取已记住的用户名 */
export function readRememberedUsername(): string | null {
  if (typeof window === 'undefined') return null;
  try {
    const value = window.localStorage.getItem(REMEMBERED_USERNAME_KEY)?.trim() ?? '';
    return value.length > 0 ? value : null;
  } catch {
    return null;
  }
}

/** 记住用户名 */
export function rememberUsername(username: string): void {
  const value = username.trim();
  if (typeof window === 'undefined' || value.length === 0) return;
  try {
    window.localStorage.setItem(REMEMBERED_USERNAME_KEY, value);
  } catch {
    void 0;
  }
}

/** 清除已记住的用户名 */
export function forgetRememberedUsername(): void {
  if (typeof window === 'undefined') return;
  try {
    window.localStorage.removeItem(REMEMBERED_USERNAME_KEY);
  } catch {
    void 0;
  }
}
