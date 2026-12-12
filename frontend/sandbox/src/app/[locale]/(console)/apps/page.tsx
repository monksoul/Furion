import { getLocale } from 'next-intl/server';
import { AppsView } from '@/components/apps/AppsView';

/** 应用工作区路由 */
export default async function AppsPage() {
  const locale = await getLocale();
  return <AppsView locale={locale} />;
}
