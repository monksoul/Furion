import type { Metadata } from 'next';
import { NextIntlClientProvider, hasLocale } from 'next-intl';
import { getLocale, getMessages, getTranslations } from 'next-intl/server';
import { notFound } from 'next/navigation';
import { THEME_INIT_SCRIPT } from '@/lib/theme-script';
import { routing } from '@/i18n/routing';
import { AppProviders } from '@/components/providers/AppProviders';
import { LocationProvider } from '@/lib/location';
import '../globals.css';

export const dynamicParams = false;

/** 构建期为每种受支持的语言各生成一套页面。 */
export function generateStaticParams() {
  return routing.locales.map((locale) => ({ locale }));
}

/** 浏览器标签与技术描述走文案表，不在布局里写死两种语言的字符串。 */
export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations('app');
  return {
    title: t('name') + ' · ' + t('tagline'),
    description: t('description'),
    icons: { icon: '../../favicon.svg' }
  };
}

/**
 * 语言段的根布局
 *
 * 首屏主题脚本以阻塞内联脚本注入，在样式表生效前写好根属性，首帧不能出现主题闪烁。
 * 语言与文案由 next-intl 在服务端就绪后一次性下发。
 */
export default async function LocaleLayout({ children }: { children: React.ReactNode }) {
  const locale = await getLocale();
  if (!hasLocale(routing.locales, locale)) {
    notFound();
  }
  const messages = await getMessages();
  return (
    <html lang={locale} dir="ltr" data-astryx-theme="neutral" suppressHydrationWarning>
      <head>
        <script>{THEME_INIT_SCRIPT}</script>
      </head>
      <body>
        <NextIntlClientProvider messages={messages}>
          <AppProviders locale={locale}><LocationProvider>{children}</LocationProvider></AppProviders>
        </NextIntlClientProvider>
      </body>
    </html>
  );
}
