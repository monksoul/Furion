import { isAppLocale, type AppLocale } from '@/lib/constants';
import { persistLocale } from '@/stores/preferences';

/** 另一种受支持的语言 */
export function alternateLocale(locale: string): AppLocale {
  return locale === 'zh-CN' ? 'en' : 'zh-CN';
}

/** 把路径里的语言段换成目标语言 */
export function swapLocalePath(pathname: string, from: string, to: string): string {
  const segments = pathname.split('/');
  const index = segments.lastIndexOf(from);
  if (index < 0) return pathname;
  segments[index] = to;
  return segments.join('/');
}

/** 把查询串里的 returnTo 语言段换成目标语言 */
function swapReturnToLocale(search: string, from: string, to: string): string {
  if (!search.includes('returnTo=')) return search;
  const params = new URLSearchParams(search);
  const returnTo = params.get('returnTo');
  if (returnTo === null) return search;
  params.set('returnTo', swapLocalePath(returnTo, from, to));
  return '?' + params.toString();
}

/** 记住语言偏好并整页切换到目标语言 */
export function switchLocale(locale: string, target: string = alternateLocale(locale)): void {
  if (!isAppLocale(target)) return;
  persistLocale(target);
  const { pathname, search, hash } = window.location;
  const nextPath = swapLocalePath(pathname, locale, target);
  const nextSearch = swapReturnToLocale(search, locale, target);
  window.location.assign(nextPath + nextSearch + hash);
}
