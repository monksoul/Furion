import { z } from 'zod';
import { consoleHref } from '@/lib/api/base';
import { MAX_PASSWORD_LENGTH, MAX_USERNAME_LENGTH, MIN_USERNAME_LENGTH, USERNAME_PATTERN } from '@/lib/constants';
import { ApiError, errorCodeMessageKey } from '@/lib/errors';
import { withQuery } from '@/lib/query';
import { safeReturnTo } from '@/components/account/login-model';

/** 首次初始化表单 */
export const SetupFormSchema = z
  .object({
    token: z.string().trim().min(1, 'validation.setupTokenRequired'),
    username: z
      .string()
      .trim()
      .min(1, 'validation.usernameRequired')
      .min(MIN_USERNAME_LENGTH, 'validation.usernameTooShort')
      .max(MAX_USERNAME_LENGTH, 'validation.usernameTooLong')
      .regex(USERNAME_PATTERN, 'validation.usernameFormat'),
    displayName: z.string().trim().max(64, 'validation.displayNameTooLong'),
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

/** 服务端字段名到表单字段 */
const FIELD_ALIASES: Readonly<Record<string, SetupFormField>> = {
  token: 'token',
  username: 'username',
  displayname: 'displayName',
  password: 'password',
};

/** 规范化服务端字段名 */
function normalizeField(raw: string): SetupFormField | null {
  return FIELD_ALIASES[raw.toLowerCase()] ?? null;
}

/** 从错误详情读取字段 */
function fieldFromDetails(details: unknown): SetupFormField | null {
  if (typeof details !== 'object' || details === null || Array.isArray(details)) return null;
  const record = details as Record<string, unknown>;
  if (typeof record.field === 'string') return normalizeField(record.field);
  for (const key of Object.keys(record)) {
    const field = normalizeField(key);
    if (field !== null) return field;
  }
  return null;
}

/** 取初始化失败对应的表单字段 */
export function setupErrorField(error: unknown): SetupFormField | null {
  if (!(error instanceof ApiError)) return null;
  return fieldFromDetails(error.details);
}

/** 取初始化失败对应字段的文案键 */
export function setupErrorFieldMessage(error: unknown): string {
  if (error instanceof ApiError) {
    const byCode = errorCodeMessageKey(error.code);
    if (byCode !== null && error.code !== 'user.validation_failed') return byCode;
  }
  switch (setupErrorField(error)) {
    case 'username':
      return 'validation.usernameFormat';
    case 'displayName':
      return 'validation.displayNameTooLong';
    case 'token':
      return 'validation.setupTokenRequired';
    case 'password':
      return 'validation.passwordRequired';
    default:
      return 'errors.invalidRequest.message';
  }
}
