'use client';

import { useMemo } from 'react';
import { useBootstrap, usePlugins } from '@/lib/api/hooks';
import type { ApiError } from '@/lib/errors';
import { pluginApps, type PluginApp } from '@/lib/apps';

/** 插件应用列表状态 */
export interface PluginAppsState {
  /** 可打开的应用 */
  apps: PluginApp[];
  /** 是否仍在加载 */
  isLoading: boolean;
  /** 是否加载失败 */
  isError: boolean;
  /** 失败原因 */
  error: ApiError | undefined;
  /** 重新加载 */
  retry: () => void;
}

/** 读取运行中插件应用 */
export function usePluginApps(enabled: boolean): PluginAppsState {
  const plugins = usePlugins(enabled);
  const bootstrap = useBootstrap({ enabled });
  const apps = useMemo(
    () => pluginApps(plugins.data?.items ?? [], bootstrap.data?.plugins ?? [], bootstrap.data?.apiPrefix ?? null),
    [plugins.data?.items, bootstrap.data?.plugins, bootstrap.data?.apiPrefix],
  );
  const isLoading = apps.length === 0 && (plugins.isLoading || bootstrap.isLoading);
  const error = plugins.error ?? bootstrap.error;
  const isError = apps.length === 0 && (plugins.error !== undefined || bootstrap.error !== undefined);

  return {
    apps,
    isLoading,
    isError,
    error,
    retry: () => {
      void plugins.mutate();
      void bootstrap.mutate();
    },
  };
}
