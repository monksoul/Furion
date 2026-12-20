'use client';

import useSWR, { type SWRResponse } from 'swr';
import { apiKeys } from '@/lib/api/keys';
import { ApiError } from '@/lib/errors';
import { PluginConfigurationSchema, type PluginConfiguration } from '@/lib/api/schemas';
import { read } from './read';

/** 插件配置节文档 */
export function usePluginConfiguration(pluginId: string | null): SWRResponse<PluginConfiguration, ApiError> {
  const key = pluginId === null ? null : apiKeys.pluginConfiguration(pluginId);
  return useSWR(key, (path: string) => read(PluginConfigurationSchema, path));
}
