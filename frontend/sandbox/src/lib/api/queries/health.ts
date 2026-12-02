'use client';

import useSWR, { type SWRResponse } from 'swr';
import { apiKeys } from '@/lib/api/keys';
import { ApiError } from '@/lib/errors';
import {
  HostHealthSchema,
  PluginHealthListSchema,
  PluginHealthSchema,
  type HostHealth,
  type PluginHealth,
  type PluginHealthList
} from '@/lib/api/schemas';
import { read } from './read';

/** 插件健康快照，不随窗口聚焦重取 */
export function usePluginHealth(id: string | null): SWRResponse<PluginHealth, ApiError> {
  return useSWR(id === null ? null : apiKeys.pluginHealth(id), (key: string) => read(PluginHealthSchema, key), {
    keepPreviousData: true,
    revalidateOnFocus: false,
    shouldRetryOnError: false
  });
}

/** 宿主健康；缺少 `health.view` 时传 `enabled=false` */
export function useHostHealth(enabled = true): SWRResponse<HostHealth, ApiError> {
  return useSWR(enabled ? apiKeys.hostHealth : null, () => read(HostHealthSchema, '/health'));
}

/** 全部运行中插件的健康 */
export function usePluginHealthList(enabled = true): SWRResponse<PluginHealthList, ApiError> {
  return useSWR(enabled ? apiKeys.pluginHealthList : null, () => read(PluginHealthListSchema, '/health/plugins'));
}
