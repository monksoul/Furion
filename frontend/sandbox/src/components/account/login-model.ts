import { z } from 'zod';
import type { useTranslations } from 'next-intl';
import { consoleHref } from '@/lib/api/base';
import { ApiError, errorCodeMessageKey, errorMessageKey } from '@/lib/errors';
import { MAX_PASSWORD_LENGTH, isAppLocale, type FlashMessage } from '@/lib/constants';
import { swapLocalePath } from '@/lib/locale-switch';

/** 登录表单：用户名与非空口令；口令长度受宿主硬上限约束。 */
export const LoginSchema = z.object({
  username: z.string().trim().min(1, 'validation.usernameRequired').max(32, 'validation.usernameTooLong'),
  // 口令上限取自身份插件，超长的请求会被后端按无效凭据拒绝。
  password: z.string().min(1, 'validation.passwordRequired').max(MAX_PASSWORD_LENGTH, 'validation.passwordTooLong')
});

/** 登录表单值。 */
export type LoginValues = z.infer<typeof LoginSchema>;

/** 一次性提示对应的说明文案键。 */
export const FLASH_DESCRIPTION_KEYS: Record<FlashMessage, string> = {
  'auth.revokeFailed': 'auth.revokeFailedDescription',
  'auth.passwordChanged': 'auth.passwordChangedDescription'
};

/**
 * 把回跳路径的语言段换成当前语言
 *
 * 语言段替换复用 locale-switch 的实现，挂载前缀与查询串都不动。
 *
 * @param pathname 站内绝对路径
 * @param base 控制台挂载前缀
 * @param locale 当前语言
 * @returns 语言段已对齐的路径；路径不含受支持的语言段时原样返回
 */
function alignReturnLocale(pathname: string, base: string, locale: string): string {
  const prefix = base.endsWith('/') ? base : base + '/';
  if (!pathname.startsWith(prefix)) return pathname;
  const rest = pathname.slice(prefix.length);
  const head = rest.split('/')[0] ?? '';
  if (!isAppLocale(head) || head === locale) return pathname;
  return prefix + swapLocalePath(rest, head, locale);
}

/**
 * 判断回跳路径是否就是登录页
 *
 * 只认「受支持的语言段 + login」结尾的路径，挂载前缀尚未解析时同样能识别。
 *
 * @param pathname 站内绝对路径
 * @param base 控制台挂载前缀
 * @returns 指向任一语言登录页时为 true
 */
function isLoginPath(pathname: string, base: string): boolean {
  const prefix = base.endsWith('/') ? base : base + '/';
  const rest = pathname.startsWith(prefix) ? pathname.slice(prefix.length) : pathname;
  const segments = rest.split('/').filter((segment) => segment.length > 0);
  const last = segments.length - 1;
  return segments.length >= 2 && isAppLocale(segments[last - 1]) && segments[last] === 'login';
}

/**
 * 校验登录回跳地址
 *
 * 只接受同源且位于控制台挂载前缀内的地址；语言段换成当前语言，
 * 指向登录页本身时回退到总览页，登录后不会原地自循环。
 *
 * @param raw 查询串里的 returnTo 原值
 * @param base 控制台挂载前缀
 * @param locale 当前语言
 * @returns 可安全跳转的站内地址；不合法时回退到总览页
 */
export function safeReturnTo(raw: string | null, base: string, locale: string): string {
  const fallback = consoleHref(base, locale, 'overview');
  if (raw === null || raw.length === 0) return fallback;
  try {
    const url = new URL(raw, window.location.origin);
    if (url.origin !== window.location.origin || !url.pathname.startsWith(base)) return fallback;
    const pathname = alignReturnLocale(url.pathname, base, locale);
    if (isLoginPath(pathname, base)) return fallback;
    return pathname + url.search;
  } catch {
    return fallback;
  }
}

/**
 * 把登录失败的错误映射成当前语言的提示
 *
 * 已知错误码先走共享错误表，其余按登录语义映射：401 凭据错误、429 限流、
 * 404 提供方不存在、502 提供方故障、5xx 与网络不可用。
 *
 * @param error 提交时捕获的错误
 * @param t 翻译函数
 * @returns 提示文案
 */
export function loginErrorMessage(error: unknown, t: ReturnType<typeof useTranslations>): string {
  if (!(error instanceof ApiError)) return t(errorMessageKey(error));
  const byCode = errorCodeMessageKey(error.code);
  if (byCode !== null) return t(byCode);
  if (error.kind === 'schema') return t(errorMessageKey(error));
  if (error.status === 401) return t('auth.invalidCredentials');
  if (error.status === 429) return t('auth.rateLimited');
  if (error.status === 404) return t('auth.providerNotFound');
  if (error.status === 502) return t('auth.providerFaulted');
  if (error.status === 0 || error.status >= 500) return t('auth.serviceUnavailable');
  return t(errorMessageKey(error));
}
