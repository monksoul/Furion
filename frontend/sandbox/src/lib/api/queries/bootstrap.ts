'use client';

import { z } from 'zod';
import useSWR, { type SWRResponse } from 'swr';
import { apiKeys } from '@/lib/api/keys';
import { ApiError } from '@/lib/errors';
import { AuthProviderSchema, BootstrapSchema, type AuthProvider, type Bootstrap } from '@/lib/api/schemas';
import { read } from './read';

/** 匿名引导载荷，用于读取大脑版本与插件前端发现。 */
export function useBootstrap(options: { enabled?: boolean } = {}): SWRResponse<Bootstrap, ApiError> {
  const enabled = options.enabled ?? true;
  return useSWR(enabled ? apiKeys.bootstrap : null, () => read(BootstrapSchema, '/frontend'), {
    revalidateOnFocus: false,
    shouldRetryOnError: false
  });
}

/** 宿主公布的认证方式。 */
export function useAuthProviders(): SWRResponse<AuthProvider[], ApiError> {
  return useSWR(apiKeys.providers, () => read(z.array(AuthProviderSchema), '/auth/providers', true), {
    revalidateOnFocus: false,
    shouldRetryOnError: false
  });
}
