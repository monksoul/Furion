import { getLocale } from 'next-intl/server';
import { LoginView } from '@/components/account/LoginView';

/** 登录路由 */
export default async function LoginPage() {
  const locale = await getLocale();
  return <LoginView locale={locale} />;
}
