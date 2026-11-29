import { getLocale } from 'next-intl/server';
import { ObserveView } from '@/components/observe/ObserveView';

/** 观测路由：渲染事件、日志、发现与指标。 */
export default async function ObservePage() {
  const locale = await getLocale();
  return <ObserveView locale={locale} />;
}
