'use client';

import useSWR, { type SWRResponse } from 'swr';
import { apiKeys } from '@/lib/api/keys';
import { ApiError } from '@/lib/errors';
import { HostMonitorSchema, type HostMonitor } from '@/lib/api/schemas';
import { read } from './read';

/** 宿主资源快照 */
export function useHostMonitor(enabled: boolean, refreshMs: number): SWRResponse<HostMonitor, ApiError> {
  return useSWR(enabled ? apiKeys.hostMonitor : null, (key: string) => read(HostMonitorSchema, key), {
    refreshInterval: refreshMs,
    keepPreviousData: true,
    revalidateOnFocus: false,
    shouldRetryOnError: false,
  });
}
