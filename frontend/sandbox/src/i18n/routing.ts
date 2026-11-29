import { defineRouting } from 'next-intl/routing';
import { DEFAULT_LOCALE, LOCALES } from '@/lib/constants';

/**
 * 路由语言表
 *
 * 语言清单与默认语言只在 `lib/constants` 维护一份，这里只做路由适配。
 * 语言段固定出现在路径最前面。
 */
export const routing = defineRouting({
  locales: LOCALES,
  defaultLocale: DEFAULT_LOCALE,
  localePrefix: 'always'
});
