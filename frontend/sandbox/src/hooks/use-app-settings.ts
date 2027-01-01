'use client';

import { useCallback, useMemo } from 'react';
import { useAppSettings, useAppSettingsMutation } from '@/lib/api/hooks';
import { useRefreshAfterWrite } from '@/hooks/use-refresh-after-write';
import type { AppSettings } from '@/lib/api/schemas';
import type { ApiError } from '@/lib/errors';
import type { PluginApp } from '@/lib/apps';

/** 应用设置状态 */
export interface AppSettingsState {
  /** 当前设置 */
  settings: AppSettings;
  /** 是否仍在加载 */
  isLoading: boolean;
  /** 是否已成功读到设置 */
  hasData: boolean;
  /** 是否正在重新读取 */
  isValidating: boolean;
  /** 加载失败的错误 */
  error: ApiError | undefined;
  /** 是否正在保存 */
  isSaving: boolean;
  /** 保存一份设置并回读 */
  save: (next: AppSettings) => Promise<AppSettings>;
  /** 重新读取 */
  reload: () => void;
}

/** 空设置 */
export const EMPTY_APP_SETTINGS: AppSettings = {
  pinnedPluginIds: [],
  groups: [],
  ungroupedPluginIds: [],
  aliases: {},
};

/** 置顶且仍然存在的应用，按置顶顺序 */
export function pinnedApps(apps: readonly PluginApp[], settings: AppSettings): PluginApp[] {
  const byId = new Map(apps.map((app) => [app.pluginId, app]));
  return settings.pinnedPluginIds.map((id) => byId.get(id)).filter((app): app is PluginApp => app !== undefined);
}

/** 全部应用，按设置里的菜单顺序 */
export function orderedApps(apps: readonly PluginApp[], settings: AppSettings): PluginApp[] {
  const byId = new Map(apps.map((app) => [app.pluginId, app]));
  const ordered: PluginApp[] = [];
  const seen = new Set<string>();
  const take = (id: string): void => {
    const app = byId.get(id);
    if (app === undefined || seen.has(id)) return;
    seen.add(id);
    ordered.push(app);
  };
  for (const group of settings.groups) {
    for (const id of group.pluginIds) take(id);
  }
  for (const id of settings.ungroupedPluginIds) take(id);
  for (const app of apps) take(app.pluginId);
  return ordered;
}

/** 菜单项显示名，有别名时用别名 */
export function menuLabel(app: PluginApp, aliases: Readonly<Record<string, string>>): string {
  const alias = aliases[app.pluginId];
  return alias === undefined || alias.length === 0 ? app.name : alias;
}

/** 一个菜单分组及其应用 */
export interface MenuSection {
  /** 分组名 */
  name: string;
  /** 分组内的应用，按分组内顺序 */
  apps: PluginApp[];
}

/** 按设置把应用拆成菜单分组，未归组的应用归入默认分组 */
export function menuSections(apps: readonly PluginApp[], settings: AppSettings, defaultName: string): MenuSection[] {
  const byId = new Map(apps.map((app) => [app.pluginId, app]));
  const assigned = new Set<string>();
  const sections: MenuSection[] = [];
  for (const group of settings.groups) {
    const groupApps = group.pluginIds
      .map((id) => byId.get(id))
      .filter((app): app is PluginApp => app !== undefined && !assigned.has(app.pluginId));
    for (const app of groupApps) assigned.add(app.pluginId);
    if (groupApps.length > 0) sections.push({ name: group.name, apps: groupApps });
  }

  const ordered = settings.ungroupedPluginIds
    .map((id) => byId.get(id))
    .filter((app): app is PluginApp => app !== undefined && !assigned.has(app.pluginId));
  for (const app of ordered) assigned.add(app.pluginId);
  const rest = [...ordered, ...apps.filter((app) => !assigned.has(app.pluginId))];
  if (rest.length > 0) sections.push({ name: defaultName, apps: rest });
  return sections;
}

/** 读取与保存应用设置 */
export function useAppSettingsState(enabled: boolean): AppSettingsState {
  const response = useAppSettings(enabled);
  const mutation = useAppSettingsMutation();
  const refreshAfterWrite = useRefreshAfterWrite();
  const settings = response.data ?? EMPTY_APP_SETTINGS;
  const save = useCallback(
    async (next: AppSettings): Promise<AppSettings> => {
      const saved = await mutation.trigger(next);
      await refreshAfterWrite(() => response.mutate(saved, { revalidate: true }));
      return saved;
    },
    [mutation, refreshAfterWrite, response],
  );
  const reload = useCallback(() => {
    void response.mutate();
  }, [response]);

  return useMemo(
    () => ({
      settings,
      isLoading: response.isLoading,
      hasData: response.data !== undefined,
      isValidating: response.isValidating,
      error: response.error,
      isSaving: mutation.isMutating,
      save,
      reload,
    }),
    [
      mutation.isMutating,
      reload,
      response.data,
      response.error,
      response.isLoading,
      response.isValidating,
      save,
      settings,
    ],
  );
}
