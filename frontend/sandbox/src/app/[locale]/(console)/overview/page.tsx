import { getLocale } from 'next-intl/server';
import { OverviewView } from '@/components/overview/OverviewView';

/** 总览路由 */
export default async function OverviewPage() {
  const locale = await getLocale();
  return <OverviewView locale={locale} />;
}
