import { z } from 'zod';
import { MAX_PASSWORD_LENGTH } from '@/lib/constants';

/**
 * 自助改密表单
 *
 * 校验消息写成翻译键，由表单按当前语言渲染。口令强度交给身份插件的口令策略，
 * 失败时按 `user.password_policy` 映射提示；这里只拦宿主硬上限 128 字符
 * 与新口令最小长度 8。
 */
export const ChangePasswordSchema = z
  .object({
    currentPassword: z.string().min(1, 'validation.currentPasswordRequired').max(MAX_PASSWORD_LENGTH, 'validation.passwordTooLong'),
    newPassword: z.string().min(8, 'validation.newPasswordTooShort').max(MAX_PASSWORD_LENGTH, 'validation.passwordTooLong'),
    confirmPassword: z.string().min(1, 'validation.confirmPasswordRequired').max(MAX_PASSWORD_LENGTH, 'validation.passwordTooLong')
  })
  .superRefine((values, context) => {
    if (values.newPassword.length > 0 && values.newPassword === values.currentPassword) {
      context.addIssue({ code: 'custom', path: ['newPassword'], message: 'validation.newPasswordUnchanged' });
    }
    if (values.confirmPassword.length > 0 && values.newPassword !== values.confirmPassword) {
      context.addIssue({ code: 'custom', path: ['confirmPassword'], message: 'validation.confirmPasswordMismatch' });
    }
  });

/** 表单值。 */
export type ChangePasswordValues = z.infer<typeof ChangePasswordSchema>;
