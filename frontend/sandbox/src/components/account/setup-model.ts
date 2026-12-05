import { z } from 'zod';
import { consoleHref } from '@/lib/api/base';
import { MAX_PASSWORD_LENGTH } from '@/lib/constants';
import { ApiError, errorCodeMessageKey } from '@/lib/errors';
import { withQuery } from '@/lib/query';
import { safeReturnTo } from '@/components/account/login-model';

/** 首次初始化表单 */
export const SetupFormSchema = z
  .object({
    token: z.string().trim().min(1, 'validation.setupTokenRequired'),
    username: z.string().trim().min(1, 'validation.usernameRequired').max(32, 'validation.usernameTooLong'),
    displayName: z.string().trim(),
    password: z
      .string()
      .min(1, 'validation.passwordRequired')
      .min(8, 'validation.setupPasswordTooShort')
      .max(MAX_PASSWORD_LENGTH, 'validation.passwordTooLong'),
    confirmPassword: z
      .string()
      .min(1, 'validation.setupConfirmPasswordRequired')
      .max(MAX_PASSWORD_LENGTH, 'validation.passwordTooLong'),
  })
  .superRefine((values, context) => {
    if (values.confirmPassword.length > 0 && values.password !== values.confirmPassword) {
      context.addIssue({ code: 'custom', path: ['confirmPassword'], message: 'validation.setupPasswordMismatch' });
    }
  });

/** 首次初始化表单值 */
export type SetupFormValues = z.infer<typeof SetupFormSchema>;

/** 首次初始化表单字段 */
export type SetupFormField = 'token' | 'username' | 'displayName' | 'password' | 'confirmPassword';

/** 首次初始化页地址 */
export function setupEntryHref(base: string, locale: string, returnTo: string): string {
  const fallback = consoleHref(base, locale, 'overview');
  if (returnTo === fallback) return consoleHref(base, locale, 'setup');
  return consoleHref(base, locale, withQuery('setup', { returnTo }));
}

/** 首次初始化后的登录地址 */
export function setupLoginHref(base: string, locale: string, rawReturnTo: string | null): string {
  if (rawReturnTo === null || rawReturnTo.length === 0) return consoleHref(base, locale, 'login');
  return consoleHref(base, locale, withQuery('login', { returnTo: safeReturnTo(rawReturnTo, base, locale) }));
}

/** 取初始化失败对应的表单字段 */
export function setupErrorField(error: unknown): SetupFormField | null {
  if (!(error instanceof ApiError)) return null;
  const details = error.details;
  if (typeof details !== 'object' || details === null || Array.isArray(details)) return null;
  const field = (details as Record<string, unknown>).field;
  if (field === 'token' || field === 'username' || field === 'displayName' || field === 'password') return field;
  return null;
}

/** 取初始化失败对应字段的文案键 */
export function setupErrorFieldMessage(error: unknown): string {
  if (error instanceof ApiError) {
    const byCode = errorCodeMessageKey(error.code);
    if (byCode !== null) return byCode;
  }
  return 'errors.invalidRequest.message';
}
