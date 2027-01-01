'use client';

import useSWR, { type SWRResponse } from 'swr';
import { apiRequest } from '@/lib/api/client';
import { apiKeys } from '@/lib/api/keys';
import { ApiError } from '@/lib/errors';
import {
  SetupInitializeResponseSchema,
  SetupStatusSchema,
  type SetupInitializeRequest,
  type SetupInitializeResult,
  type SetupStatus,
} from '@/lib/api/schemas';
import { read } from './read';

/** 首次初始化状态读取选项 */
export interface SetupStatusOptions {
  /** 是否发请求 */
  enabled?: boolean;
}

/** 某个认证提供方的初始化状态 */
export interface SetupProviderStatus {
  /** 认证提供方插件标识 */
  providerId: string;
  /** 初始化状态 */
  status: SetupStatus;
}

/** 读取首次初始化状态 */
export function useSetupStatus(
  providerId: string | null,
  options: SetupStatusOptions = {},
): SWRResponse<SetupStatus, ApiError> {
  const enabled = options.enabled ?? true;
  const key = enabled && providerId !== null ? apiKeys.setupStatus(providerId) : null;
  return useSWR(key, (path: string) => read(SetupStatusSchema, path, true), {
    revalidateOnFocus: false,
    shouldRetryOnError: false,
  });
}

/** 在多个认证提供方中找出需要初始化的那一个 */
export function useFirstSetupStatus(
  providerIds: string[] | null,
  options: SetupStatusOptions = {},
): SWRResponse<SetupProviderStatus | null, ApiError> {
  const enabled = options.enabled ?? true;
  const key = enabled && providerIds !== null && providerIds.length > 0 ? ['setup-statuses', ...providerIds] : null;
  return useSWR(
    key,
    async () => {
      let first: SetupProviderStatus | null = null;
      let lastError: unknown = null;
      for (const providerId of providerIds ?? []) {
        try {
          const status = await read(SetupStatusSchema, apiKeys.setupStatus(providerId), true);
          if (status.setupRequired) {
            return { providerId, status };
          }
          first ??= { providerId, status };
        } catch (error) {
          lastError = error;
        }
      }
      if (first === null && lastError !== undefined) throw lastError;
      return first;
    },
    {
      revalidateOnFocus: false,
      shouldRetryOnError: false,
    },
  );
}

/** 初始化第一个管理员 */
export async function initializeSetup(
  providerId: string,
  values: SetupInitializeRequest,
): Promise<SetupInitializeResult> {
  const parsed = SetupInitializeResponseSchema.safeParse(
    await apiRequest<unknown>(apiKeys.setupInitialize(providerId), {
      method: 'POST',
      anonymous: true,
      retryAuth: false,
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(values),
    }),
  );
  if (!parsed.success) {
    throw new ApiError({
      status: 0,
      code: 'console.schema_mismatch',
      message: 'The setup response does not match the console contract.',
      kind: 'schema',
    });
  }
  return parsed.data;
}
