'use client';

import useSWR, { type SWRResponse } from 'swr';
import { apiKeys } from '@/lib/api/keys';
import { ApiError } from '@/lib/errors';
import { CompositionSchema, HostMonitorSchema, type Composition, type HostMonitor } from '@/lib/api/schemas';
import { read } from './read';

/** 模块装配快照 */
export function useComposition(enabled: boolean): SWRResponse<Composition, ApiError> {
  return useSWR(enabled ? apiKeys.composition : null, (key: string) => read(CompositionSchema, key), {
    revalidateOnFocus: false,
  });
}

/** 宿主资源快照 */
export function useHostMonitor(enabled: boolean, refreshMs: number): SWRResponse<HostMonitor, ApiError> {
  return useSWR(enabled ? apiKeys.hostMonitor : null, (key: string) => read(HostMonitorSchema, key), {
    refreshInterval: refreshMs,
    keepPreviousData: true,
    revalidateOnFocus: false,
    shouldRetryOnError: false,
  });
}
