import { getLocale } from 'next-intl/server';
import { ConsoleShell } from '@/components/shell/ConsoleShell';
import type { AppLocale } from '@/lib/constants';

/**
 * 已认证工作区的路由布局。
 *
 * 语言段已由 `[locale]` 段校验，这里只把字符串收敛为语言枚举交给外壳。
 */
export default async function ConsoleLayout({ children }: { children: React.ReactNode }) {
  const locale = await getLocale();
  return <ConsoleShell locale={locale as AppLocale}>{children}</ConsoleShell>;
}
