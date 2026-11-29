import { isAppLocale, type AppLocale } from '@/lib/constants';
import { persistLocale } from '@/stores/preferences';

/** 另一种受支持的语言。控制台只提供中文与英文两种。 */
export function alternateLocale(locale: string): AppLocale {
  return locale === 'zh-CN' ? 'en' : 'zh-CN';
}

/**
 * 把路径里的语言段换成目标语言
 *
 * 只改整段匹配的首个语言段，挂载前缀、插件标识与查询串都不动。
 *
 * @param pathname 原路径
 * @param from 原语言
 * @param to 目标语言
 * @returns 替换后的路径，路径里没有语言段时原样返回
 */
export function swapLocalePath(pathname: string, from: string, to: string): string {
  const segments = pathname.split('/');
  const index = segments.indexOf(from);
  if (index < 0) return pathname;
  segments[index] = to;
  return segments.join('/');
}

/**
 * 把查询串里的 returnTo 语言段换成目标语言
 *
 * @param search 原查询串，带前导问号
 * @param from 原语言
 * @param to 目标语言
 * @returns 处理后的查询串，没有 returnTo 时原样返回
 */
function swapReturnToLocale(search: string, from: string, to: string): string {
  if (!search.includes('returnTo=')) return search;
  const params = new URLSearchParams(search);
  const returnTo = params.get('returnTo');
  if (returnTo === null) return search;
  params.set('returnTo', swapLocalePath(returnTo, from, to));
  return '?' + params.toString();
}

/**
 * 记住语言偏好并整页切换到目标语言
 *
 * 静态导出下每种语言是一棵独立页面，切换必须整页导航，
 * 当前路径、查询串、锚点与登录回跳地址都要保留。
 *
 * @param locale 当前语言
 * @param target 目标语言，默认取另一种受支持的语言
 */
export function switchLocale(locale: string, target: string = alternateLocale(locale)): void {
  if (!isAppLocale(target)) return;
  persistLocale(target);
  const { pathname, search, hash } = window.location;
  const nextPath = swapLocalePath(pathname, locale, target);
  const nextSearch = swapReturnToLocale(search, locale, target);
  window.location.assign(nextPath + nextSearch + hash);
}
