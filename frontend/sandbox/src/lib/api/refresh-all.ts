import { mutate } from 'swr';
import { apiKeys } from '@/lib/api/keys';
import { useUi } from '@/stores/ui';

let pendingRefreshes = 0;
let lastRefreshAt = 0;

/** 同一时刻的总览挂载刷新与动作刷新合并为一次 */
const REFRESH_DEDUPE_MS = 300;

/** 与顶部刷新按钮一致的全量刷新；可排除刚卸载插件的详情与健康，避免 404 */
export async function refreshAllSurfaces(removedPluginId?: string): Promise<void> {
  const now = Date.now();
  if (now - lastRefreshAt < REFRESH_DEDUPE_MS) return;
  lastRefreshAt = now;

  const removedDetail = removedPluginId === undefined ? null : apiKeys.plugin(removedPluginId);
  const removedHealth = removedPluginId === undefined ? null : apiKeys.pluginHealth(removedPluginId);
  const isRemovedKey = (key: unknown): boolean => {
    if (typeof key !== 'string') return false;
    if (removedDetail !== null && (key === removedDetail || key.startsWith(removedDetail + '?'))) return true;
    return removedHealth !== null && key === removedHealth;
  };

  pendingRefreshes += 1;
  useUi.getState().setRefreshingAll(true);
  try {
    await mutate((key) => !isRemovedKey(key));
  } finally {
    pendingRefreshes -= 1;
    if (pendingRefreshes === 0) useUi.getState().setRefreshingAll(false);
  }
}
