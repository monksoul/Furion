'use client';

import useSWRMutation from 'swr/mutation';
import { apiRequest } from '@/lib/api/client';
import { apiKeys } from '@/lib/api/keys';
import { ApiError } from '@/lib/errors';
import { getProvider } from '@/lib/auth/session';
import {
  OperationResultSchema,
  SettingsWriteSchema,
  type OperationResult,
  type SettingsWrite,
  type TrustedAuthor
} from '@/lib/api/schemas';

/** 通过 useSWRMutation 写入一次生命周期动作。 */
export function useLifecycleMutation(): ReturnType<typeof useSWRMutation<OperationResult, ApiError, string, { path: string; method: 'POST' | 'DELETE' }>> {
  return useSWRMutation(
    apiKeys.plugins,
    async (_key, { arg }: { arg: { path: string; method: 'POST' | 'DELETE' } }) => {
      const parsed = OperationResultSchema.safeParse(await apiRequest<unknown>(arg.path, { method: arg.method }));
      if (!parsed.success) {
        throw new ApiError({
          status: 0,
          code: 'console.schema_mismatch',
          message: 'The operation response does not match the console contract.',
          kind: 'schema'
        });
      }
      return parsed.data;
    }
  );
}

/** 通过 useSWRMutation 写入一个配置键。 */
export function useSettingsMutation(): ReturnType<typeof useSWRMutation<SettingsWrite, ApiError, string, { key: string; value: string | null }>> {
  return useSWRMutation(
    '/settings',
    async (_key, { arg }: { arg: { key: string; value: string | null } }) => {
      const parsed = SettingsWriteSchema.safeParse(
        await apiRequest<unknown>('settings/' + encodeURIComponent(arg.key), {
          method: 'PUT',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ value: arg.value })
        })
      );
      if (!parsed.success) {
        throw new ApiError({
          status: 0,
          code: 'console.schema_mismatch',
          message: 'The settings response does not match the console contract.',
          kind: 'schema'
        });
      }
      return parsed.data;
    }
  );
}

/** 通过 useSWRMutation 批准受信作者。 */
export function useApproveAuthorMutation(): ReturnType<typeof useSWRMutation<TrustedAuthor, ApiError, string, { fingerprint: string; label: string | null }>> {
  return useSWRMutation(
    apiKeys.trustedAuthors,
    async (_key, { arg }: { arg: { fingerprint: string; label: string | null } }) => {
      return apiRequest<TrustedAuthor>('plugins/trusted-authors', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ fingerprint: arg.fingerprint, label: arg.label })
      });
    }
  );
}

/** 通过 useSWRMutation 撤销运行时受信作者。 */
export function useRevokeAuthorMutation(): ReturnType<typeof useSWRMutation<void, ApiError, string, { fingerprint: string }>> {
  return useSWRMutation(
    apiKeys.trustedAuthors,
    async (_key, { arg }: { arg: { fingerprint: string } }) =>
      apiRequest<void>('plugins/trusted-authors/' + encodeURIComponent(arg.fingerprint), { method: 'DELETE' })
  );
}

/**
 * 自助修改当前账号口令。
 *
 * 走身份插件的 `POST /profile/password`，成功后服务端吊销该账号全部令牌，
 * 调用方必须清掉本地会话并回到登录页。
 */
export function useChangePassword(): ReturnType<typeof useSWRMutation<void, ApiError, string, { currentPassword: string; newPassword: string }>> {
  return useSWRMutation(
    'profile/password',
    async (_key, { arg }: { arg: { currentPassword: string; newPassword: string } }) => {
      const provider = getProvider();
      if (!provider) {
        throw new ApiError({ status: 0, message: 'No authentication provider is selected; sign in again.' });
      }

      await apiRequest<void>(encodeURIComponent(provider) + '/profile/password', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ currentPassword: arg.currentPassword, newPassword: arg.newPassword })
      });
    }
  );
}
