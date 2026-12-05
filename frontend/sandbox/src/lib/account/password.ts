import { z } from 'zod';
import { MAX_PASSWORD_LENGTH } from '@/lib/constants';

/** 自助改密表单 */
export const ChangePasswordSchema = z
  .object({
    currentPassword: z
      .string()
      .min(1, 'validation.currentPasswordRequired')
      .max(MAX_PASSWORD_LENGTH, 'validation.passwordTooLong'),
    newPassword: z
      .string()
      .min(8, 'validation.newPasswordTooShort')
      .max(MAX_PASSWORD_LENGTH, 'validation.passwordTooLong'),
    confirmPassword: z
      .string()
      .min(1, 'validation.confirmPasswordRequired')
      .max(MAX_PASSWORD_LENGTH, 'validation.passwordTooLong'),
  })
  .superRefine((values, context) => {
    if (values.newPassword.length > 0 && values.newPassword === values.currentPassword) {
      context.addIssue({ code: 'custom', path: ['newPassword'], message: 'validation.newPasswordUnchanged' });
    }
    if (values.confirmPassword.length > 0 && values.newPassword !== values.confirmPassword) {
      context.addIssue({ code: 'custom', path: ['confirmPassword'], message: 'validation.confirmPasswordMismatch' });
    }
  });

/** 表单值 */
export type ChangePasswordValues = z.infer<typeof ChangePasswordSchema>;
