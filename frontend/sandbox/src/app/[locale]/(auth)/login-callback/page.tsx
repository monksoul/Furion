import { getLocale } from 'next-intl/server';
import { ExternalLoginCallbackView } from '@/components/account/ExternalLoginCallbackView';

/** 外部登录回调路由 */
export default async function ExternalLoginCallbackPage() {
  const locale = await getLocale();
  return <ExternalLoginCallbackView locale={locale} />;
}
