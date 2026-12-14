import { z } from 'zod';
import type { useTranslations } from 'next-intl';
import { apiUrl, consoleHref } from '@/lib/api/base';
import { ApiError, errorCodeMessageKey, errorMessageKey } from '@/lib/errors';
import { MAX_PASSWORD_LENGTH, isAppLocale, type FlashMessage } from '@/lib/constants';
import { swapLocalePath } from '@/lib/locale-switch';
import { withQuery } from '@/lib/query';

/** 登录表单 */
export const LoginSchema = z.object({
  username: z.string().trim().min(1, 'validation.usernameRequired').max(32, 'validation.usernameTooLong'),
  password: z.string().min(1, 'validation.passwordRequired').max(MAX_PASSWORD_LENGTH, 'validation.passwordTooLong'),
});

/** 登录表单值 */
export type LoginValues = z.infer<typeof LoginSchema>;

/** 一次性提示对应的描述文案键 */
export const FLASH_DESCRIPTION_KEYS: Record<FlashMessage, string> = {
  'auth.revokeFailed': 'auth.revokeFailedDescription',
  'auth.passwordChanged': 'auth.passwordChangedDescription',
  'auth.sessionExpired': 'auth.sessionExpiredDescription',
  'auth.setupComplete': 'auth.setupCompleteDescription',
};

/** 把回跳路径的语言段换成当前语言 */
function alignReturnLocale(pathname: string, base: string, locale: string): string {
  const prefix = base.endsWith('/') ? base : base + '/';
  if (!pathname.startsWith(prefix)) return pathname;
  const rest = pathname.slice(prefix.length);
  const head = rest.split('/')[0] ?? '';
  if (!isAppLocale(head) || head === locale) return pathname;
  return prefix + swapLocalePath(rest, head, locale);
}

/** 判断回跳路径是否指向认证入口 */
function isAuthEntryPath(pathname: string, base: string): boolean {
  const prefix = base.endsWith('/') ? base : base + '/';
  const rest = pathname.startsWith(prefix) ? pathname.slice(prefix.length) : pathname;
  const segments = rest.split('/').filter((segment) => segment.length > 0);
  const last = segments.length - 1;
  if (segments[last] === 'login-callback') {
    return last >= 1 && isAppLocale(segments[last - 1] ?? '');
  }
  if (segments[last] === 'callback' && segments[last - 1] === 'login') {
    return last >= 2 && isAppLocale(segments[last - 2] ?? '');
  }
  if (segments.length < 2 || !isAppLocale(segments[last - 1])) return false;
  return segments[last] === 'login' || segments[last] === 'setup';
}

/** 校验登录回跳地址 */
export function safeReturnTo(raw: string | null, base: string, locale: string): string {
  const fallback = consoleHref(base, locale, 'overview');
  if (raw === null || raw.length === 0) return fallback;
  try {
    const url = new URL(raw, window.location.origin);
    if (url.origin !== window.location.origin || !url.pathname.startsWith(base)) return fallback;
    const pathname = alignReturnLocale(url.pathname, base, locale);
    if (isAuthEntryPath(pathname, base)) return fallback;
    return pathname + url.search;
  } catch {
    return fallback;
  }
}

/** 把登录失败错误转成当前语言的提示文案 */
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

/** 构造外部登录完成后的控制台回调地址 */
export function externalLoginCallbackHref(base: string, locale: string, returnTo: string): string {
  return consoleHref(base, locale, withQuery('login-callback', { returnTo }));
}

/** 构造跳转式认证入口地址 */
export function externalChallengeHref(providerId: string, apiBase: string, callbackHref: string): string {
  return withQuery(apiUrl('auth/' + encodeURIComponent(providerId) + '/challenge', apiBase), {
    returnTo: callbackHref,
  });
}
