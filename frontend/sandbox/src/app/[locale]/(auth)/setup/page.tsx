import { getLocale } from 'next-intl/server';
import { SetupView } from '@/components/account/SetupView';

/** 首次初始化路由 */
export default async function SetupPage() {
  const locale = await getLocale();
  return <SetupView locale={locale} />;
}
