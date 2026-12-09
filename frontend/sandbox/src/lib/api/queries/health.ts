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
  type PluginHealthList,
} from '@/lib/api/schemas';
import { read } from './read';

/** 页面挂载时强制取最新数据，避免异步落账后仍显示旧缓存 */
const REFRESH_ON_MOUNT = { revalidateOnMount: true, dedupingInterval: 0 } as const;

/** 插件健康快照 */
export function usePluginHealth(id: string | null): SWRResponse<PluginHealth, ApiError> {
  return useSWR(id === null ? null : apiKeys.pluginHealth(id), (key: string) => read(PluginHealthSchema, key), {
    ...REFRESH_ON_MOUNT,
    keepPreviousData: true,
    revalidateOnFocus: false,
    shouldRetryOnError: false,
  });
}

/** 宿主健康 */
export function useHostHealth(enabled = true): SWRResponse<HostHealth, ApiError> {
  return useSWR(enabled ? apiKeys.hostHealth : null, () => read(HostHealthSchema, '/health'), REFRESH_ON_MOUNT);
}

/** 全部运行中插件的健康 */
export function usePluginHealthList(enabled = true): SWRResponse<PluginHealthList, ApiError> {
  return useSWR(
    enabled ? apiKeys.pluginHealthList : null,
    () => read(PluginHealthListSchema, '/health/plugins'),
    REFRESH_ON_MOUNT,
  );
}
