import { defineRouting } from 'next-intl/routing';
import { DEFAULT_LOCALE, LOCALES } from '@/lib/constants';

/**
 * 路由语言表
 *
 * 语言清单与默认语言来自 `lib/constants`；语言段固定在路径最前面
 */
export const routing = defineRouting({
  locales: LOCALES,
  defaultLocale: DEFAULT_LOCALE,
  localePrefix: 'always'
});
