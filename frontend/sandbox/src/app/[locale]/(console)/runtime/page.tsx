import { getLocale } from 'next-intl/server';
import { RuntimeView } from '@/components/runtime/RuntimeView';

/** 运行路由 */
export default async function RuntimePage() {
  const locale = await getLocale();
  return <RuntimeView locale={locale} />;
}
