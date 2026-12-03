/** 从页面路径解析控制台挂载基地址 */
export function resolveAdminBase(pathname: string, locale: string): string {
  if (pathname.length === 0) return '/';
  if (locale.length > 0) {
    const marker = '/' + locale + '/';
    const index = pathname.lastIndexOf(marker);
    if (index >= 0) {
      return pathname.slice(0, index + 1);
    }
  }
  const lastSlash = pathname.lastIndexOf('/');
  return lastSlash > 0 ? pathname.slice(0, lastSlash + 1) : '/';
}

let configuredApiPrefix: string | null = null;

/** 规范化挂载前缀 */
export function normalizeBase(prefix: string): string {
  const trimmed = prefix.trim();
  if (trimmed.length === 0) return '/';
  const withLeading = trimmed.startsWith('/') ? trimmed : '/' + trimmed;
  return withLeading.endsWith('/') ? withLeading : withLeading + '/';
}

/** 前缀必须是站内绝对路径 */
function isSafePrefix(prefix: string): boolean {
  return !/[\s\\]/.test(prefix) && !prefix.includes('://') && !prefix.startsWith('//');
}

/** 设置登录引导返回的 apiPrefix */
export function setApiPrefix(prefix: string): void {
  if (!isSafePrefix(prefix)) return;
  configuredApiPrefix = normalizeBase(prefix);
}

/** 清除已设置的 apiPrefix */
export function resetApiPrefix(): void {
  configuredApiPrefix = null;
}

/** 管理 API 请求的基地址 */
export function getApiBase(): string {
  if (configuredApiPrefix !== null) return configuredApiPrefix;
  if (typeof window === 'undefined') return '/';
  return resolveAdminBase(window.location.pathname, document.documentElement.lang || 'zh-CN');
}

/** 把相对路径拼到挂载基地址上 */
export function apiUrl(path: string, base: string = getApiBase()): string {
  const cleanBase = base.endsWith('/') ? base : base + '/';
  const cleanPath = path.startsWith('/') ? path.slice(1) : path;
  return cleanBase + cleanPath;
}

/** 构造当前挂载与语言下的控制台绝对路由 */
export function consoleHref(base: string, locale: string, path: string): string {
  const cleanBase = base.endsWith('/') ? base : base + '/';
  const cleanPath = path.startsWith('/') ? path.slice(1) : path;
  const queryIndex = cleanPath.indexOf('?');
  const pathname = queryIndex >= 0 ? cleanPath.slice(0, queryIndex) : cleanPath;
  const query = queryIndex >= 0 ? cleanPath.slice(queryIndex) : '';
  const normalizedPath = pathname.endsWith('/') ? pathname : pathname + '/';
  return cleanBase + locale + '/' + normalizedPath + query;
}
