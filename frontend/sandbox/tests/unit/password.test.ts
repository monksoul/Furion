import { describe, expect, it } from 'vitest';
import { ChangePasswordSchema } from '@/lib/account/password';
import { ApiError, errorMessageKey, errorNextStepKey } from '@/lib/errors';

describe('自助改密表单', () => {
  it('三个口令字段都必填', () => {
    const parsed = ChangePasswordSchema.safeParse({ currentPassword: '', newPassword: '', confirmPassword: '' });
    expect(parsed.success).toBe(false);
    const paths = parsed.success ? [] : parsed.error.issues.map((issue) => issue.path.join('.'));
    expect(paths).toContain('currentPassword');
    expect(paths).toContain('newPassword');
    expect(paths).toContain('confirmPassword');
  });

  it('新口令必须与确认一致', () => {
    const parsed = ChangePasswordSchema.safeParse({
      currentPassword: 'Valid1!Password',
      newPassword: 'Another1!Password',
      confirmPassword: 'Another2!Password',
    });
    expect(parsed.success).toBe(false);
    const messages = parsed.success ? [] : parsed.error.issues.map((issue) => issue.message);
    expect(messages).toContain('validation.confirmPasswordMismatch');
  });

  it('新口令不能与当前口令相同', () => {
    const parsed = ChangePasswordSchema.safeParse({
      currentPassword: 'Valid1!Password',
      newPassword: 'Valid1!Password',
      confirmPassword: 'Valid1!Password',
    });
    expect(parsed.success).toBe(false);
    const messages = parsed.success ? [] : parsed.error.issues.map((issue) => issue.message);
    expect(messages).toContain('validation.newPasswordUnchanged');
  });

  it('合规输入通过校验', () => {
    const parsed = ChangePasswordSchema.safeParse({
      currentPassword: 'Valid1!Password',
      newPassword: 'Another1!Password',
      confirmPassword: 'Another1!Password',
    });
    expect(parsed.success).toBe(true);
  });

  it('口令长度上限与后端硬上限 128 对齐', () => {
    const maxLength = 'A1!' + 'x'.repeat(125);
    const other = 'C1!' + 'y'.repeat(125);
    expect(maxLength).toHaveLength(128);
    expect(
      ChangePasswordSchema.safeParse({
        currentPassword: other,
        newPassword: maxLength,
        confirmPassword: maxLength,
      }).success,
    ).toBe(true);

    const tooLong = 'A1!' + 'x'.repeat(126);
    const parsed = ChangePasswordSchema.safeParse({
      currentPassword: other,
      newPassword: tooLong,
      confirmPassword: tooLong,
    });
    expect(parsed.success).toBe(false);
    const messages = parsed.success ? [] : parsed.error.issues.map((issue) => issue.message);
    expect(messages).toContain('validation.passwordTooLong');
  });

  it('新口令最小长度 8 由前端先拦截', () => {
    const parsed = ChangePasswordSchema.safeParse({
      currentPassword: 'Valid1!Password',
      newPassword: 'A1!shrt',
      confirmPassword: 'A1!shrt',
    });
    expect(parsed.success).toBe(false);
    const messages = parsed.success ? [] : parsed.error.issues.map((issue) => issue.message);
    expect(messages).toContain('validation.newPasswordTooShort');
  });
});

describe('改密失败提示', () => {
  it('当前口令错误映射到专用文案', () => {
    const error = new ApiError({
      status: 403,
      code: 'furion-identity.user.current_password_incorrect',
      message: 'wrong',
    });
    expect(errorMessageKey(error)).toBe('errors.currentPassword.message');
    expect(errorNextStepKey(error)).toBe('errors.currentPassword.next');
  });

  it('不带插件前缀的码同样可映射', () => {
    const error = new ApiError({ status: 403, code: 'user.current_password_incorrect', message: 'wrong' });
    expect(errorMessageKey(error)).toBe('errors.currentPassword.message');
  });

  it('口令策略不满足映射到专用文案', () => {
    const error = new ApiError({ status: 409, code: 'furion-identity.user.password_policy', message: 'weak' });
    expect(errorMessageKey(error)).toBe('errors.passwordPolicy.message');
    expect(errorNextStepKey(error)).toBe('errors.passwordPolicy.next');
  });

  it('请求校验失败映射到请求无效文案', () => {
    const error = new ApiError({ status: 400, code: 'user.validation_failed', message: 'invalid' });
    expect(errorMessageKey(error)).toBe('errors.invalidRequest.message');
    expect(errorNextStepKey(error)).toBe('errors.invalidRequest.next');
  });

  it('带插件前缀的校验失败码同样可映射', () => {
    const error = new ApiError({ status: 400, code: 'furion-identity.user.validation_failed', message: 'invalid' });
    expect(errorMessageKey(error)).toBe('errors.invalidRequest.message');
  });

  it('其它失败仍按状态兜底', () => {
    const error = new ApiError({ status: 429, code: 'identity.rate_limited', message: 'slow down' });
    expect(errorMessageKey(error)).toBe('errors.rateLimited.message');
  });
});
