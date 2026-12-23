import { getLocale } from 'next-intl/server';
import { AccessView } from '@/components/access/AccessView';

/** 访问工作区路由 */
export default async function AccessPage() {
  const locale = await getLocale();
  return <AccessView locale={locale} />;
}
