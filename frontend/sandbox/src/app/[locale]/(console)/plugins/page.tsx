import { getLocale } from 'next-intl/server';
import { PluginsView } from '@/components/plugins/PluginsView';

/** 插件路由：渲染插件列表与详情。 */
export default async function PluginsPage() {
  const locale = await getLocale();
  return <PluginsView locale={locale} />;
}
