'use client';

import useSWR, { type SWRResponse } from 'swr';
import { apiKeys } from '@/lib/api/keys';
import { ApiError } from '@/lib/errors';
import { AppSettingsSchema, type AppSettings } from '@/lib/api/schemas';
import { read } from './read';

/** 应用工作区设置 */
export function useAppSettings(enabled = true): SWRResponse<AppSettings, ApiError> {
  return useSWR(enabled ? apiKeys.appSettings : null, (path: string) => read(AppSettingsSchema, path));
}
