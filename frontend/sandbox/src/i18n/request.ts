import * as rootParams from 'next/root-params';
import { hasLocale } from 'next-intl';
import { getRequestConfig } from 'next-intl/server';
import { notFound } from 'next/navigation';
import { routing } from './routing';
import zhCN from '../../messages/zh-CN.json';
import en from '../../messages/en.json';

/** 按当前路由段装载该语言的文案 */
export default getRequestConfig(async () => {
  const requested = await rootParams.locale();
  if (!hasLocale(routing.locales, requested)) {
    notFound();
  }
  return {
    locale: requested,
    messages: requested === 'zh-CN' ? zhCN : en,
  };
});
