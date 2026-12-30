'use client';

import useSWR, { type SWRResponse } from 'swr';
import { apiKeys } from '@/lib/api/keys';
import { ApiError } from '@/lib/errors';
import { FrontendScriptsSchema, type FrontendScripts } from '@/lib/api/schemas';
import { read } from './read';

/** 前端脚本注入配置 */
export function useFrontendScripts(enabled = true): SWRResponse<FrontendScripts, ApiError> {
  return useSWR(enabled ? apiKeys.frontendScripts : null, (path: string) => read(FrontendScriptsSchema, path));
}
