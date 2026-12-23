'use client';

import useSWRMutation from 'swr/mutation';
import { apiRequest } from '@/lib/api/client';
import { ApiError } from '@/lib/errors';

/** 一次访问管理面写操作 */
export interface AccessMutationInput {
  /** 端点路径 */
  path: string;
  /** HTTP 方法 */
  method: 'POST' | 'PUT' | 'DELETE';
  /** 请求体，没有请求体时不带 */
  body?: unknown;
}

/** 发起一次访问管理面写操作 */
export function useAccessMutation(): ReturnType<typeof useSWRMutation<void, ApiError, string, AccessMutationInput>> {
  return useSWRMutation('access', async (_key, { arg }: { arg: AccessMutationInput }) => {
    await apiRequest<unknown>(arg.path, {
      method: arg.method,
      headers: arg.body === undefined ? undefined : { 'Content-Type': 'application/json' },
      body: arg.body === undefined ? undefined : JSON.stringify(arg.body),
    });
  });
}
