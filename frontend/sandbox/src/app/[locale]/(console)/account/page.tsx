import { getLocale } from 'next-intl/server';
import { AccountView } from '@/components/account/AccountView';

/** 账户路由 */
export default async function AccountPage() {
  const locale = await getLocale();
  return <AccountView locale={locale} />;
}
