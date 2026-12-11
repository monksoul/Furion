'use client';

import useSWR, { type SWRResponse } from 'swr';
import { apiKeys } from '@/lib/api/keys';
import { ApiError } from '@/lib/errors';
import {
  DiscoverySchema,
  EventListSchema,
  LogListSchema,
  MetricsSchema,
  WatchdogSchema,
  type Discovery,
  type EventList,
  type LogList,
  type Metrics,
  type Watchdog,
} from '@/lib/api/schemas';
import { read } from './read';

/** 事件缓冲 */
export function useEvents(
  plugin: string | null,
  level: string | null,
  eventType: string | null,
  page: number,
  refreshMs: number | null,
): SWRResponse<EventList, ApiError> {
  return useSWR(apiKeys.events(plugin, level, eventType, page), (key: string) => read(EventListSchema, key), {
    refreshInterval: refreshMs ?? 0,
    keepPreviousData: true,
  });
}

/** 日志缓冲 */
export function useLogs(
  level: string | null,
  search: string | null,
  page: number,
  refreshMs: number | null,
): SWRResponse<LogList, ApiError> {
  return useSWR(apiKeys.logs(level, search, page), (key: string) => read(LogListSchema, key), {
    refreshInterval: refreshMs ?? 0,
    keepPreviousData: true,
  });
}

/** 发现汇总与最新一页记录 */
export function useDiscovery(plugin: string | null): SWRResponse<Discovery, ApiError> {
  return useSWR(apiKeys.discovery(plugin), (key: string) => read(DiscoverySchema, key), {
    keepPreviousData: true,
  });
}

/** 看门狗超时与执行中守卫明细 */
export function useWatchdog(plugin: string | null, limit: number): SWRResponse<Watchdog, ApiError> {
  return useSWR(apiKeys.watchdog(plugin, limit), (key: string) => read(WatchdogSchema, key), {
    keepPreviousData: true,
    revalidateOnFocus: false,
    shouldRetryOnError: false,
  });
}

/** 投递、缓冲与看门狗指标 */
export function useMetrics(): SWRResponse<Metrics, ApiError> {
  return useSWR(apiKeys.metrics, () => read(MetricsSchema, '/observability/metrics'));
}
