import { getLocale } from 'next-intl/server';
import { OverviewView } from '@/components/overview/OverviewView';

/** 总览路由：渲染宿主与插件的运行状态。 */
export default async function OverviewPage() {
  const locale = await getLocale();
  return <OverviewView locale={locale} />;
}
