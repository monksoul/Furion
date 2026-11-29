import * as rootParams from 'next/root-params';
import { hasLocale } from 'next-intl';
import { getRequestConfig } from 'next-intl/server';
import { notFound } from 'next/navigation';
import { routing } from './routing';
import zhCN from '../../messages/zh-CN.json';
import en from '../../messages/en.json';

/**
 * 按当前路由段装载该语言的文案。
 *
 * 语言段由路由校验过；这里再判一次，未知语言直接 404 而不是静默回退到默认语言。
 * 中英文文案在构建期整体打进产物，不产生运行时请求。
 */
export default getRequestConfig(async () => {
  const requested = await rootParams.locale();
  if (!hasLocale(routing.locales, requested)) {
    notFound();
  }
  return {
    locale: requested,
    messages: requested === 'zh-CN' ? zhCN : en
  };
});
