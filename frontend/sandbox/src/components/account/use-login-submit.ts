'use client';

import { useState } from 'react';
import { apiRequest } from '@/lib/api/client';
import { LoginResponseSchema } from '@/lib/api/schemas';
import { applyTokens } from '@/lib/auth/session';
import { bootSession } from '@/lib/auth/boot';
import { ApiError } from '@/lib/errors';
import { replaceLocation } from '@/components/account/navigation';
import type { LoginValues } from '@/components/account/login-model';

/** 登录提交状态。 */
export interface LoginSubmitState {
  /** 是否正在提交。 */
  submitting: boolean;
  /** 提交失败的错误；成功或未提交时为 null。 */
  error: unknown;
  /** 提交凭据并进入控制台。 */
  submit: (values: LoginValues) => Promise<void>;
}

/**
 * 登录提交
 *
 * 成功后把令牌写进内存会话并跳回目标地址；失败保留在页内展示，
 * 期间不把凭据写进任何持久化存储或日志。
 *
 * @param provider 当前认证方式插件标识
 * @param returnTo 登录后跳转的站内地址
 * @returns 提交状态与提交函数
 */
export function useLoginSubmit(provider: string | null, returnTo: string): LoginSubmitState {
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<unknown>(null);

  const submit = async (values: LoginValues): Promise<void> => {
    if (provider === null) return;
    setSubmitting(true);
    setError(null);
    try {
      const raw = await apiRequest<unknown>('auth/' + encodeURIComponent(provider) + '/login', {
        method: 'POST',
        anonymous: true,
        retryAuth: false,
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(values)
      });
      const parsed = LoginResponseSchema.safeParse(raw);
      if (!parsed.success) {
        setError(new ApiError({ status: 0, code: 'console.schema_mismatch', message: 'Login response mismatch', kind: 'schema' }));
        return;
      }
      applyTokens(parsed.data.tokens, provider);
      await bootSession(true);
      replaceLocation(returnTo);
    } catch (submitError) {
      setError(submitError);
    } finally {
      setSubmitting(false);
    }
  };

  return { submitting, error, submit };
}
