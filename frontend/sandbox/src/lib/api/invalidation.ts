import { mutate } from 'swr';
import { apiKeys } from '@/lib/api/keys';
import { refreshAllSurfaces } from '@/lib/api/refresh-all';

/** 生命周期动作后等待后台落账的刷新时点：1s / 3s / 10s / 18s / 25s */
const SETTLE_REFRESH_DELAYS = [1000, 3000, 10_000, 18_000, 25_000];
const settleTimers = new Map<string, ReturnType<typeof setTimeout>[]>();

/** 清掉指定插件的健康缓存 */
export async function clearPluginHealth(id: string): Promise<void> {
  await mutate(apiKeys.pluginHealth(id), undefined, { revalidate: false });
}

/** 重新验证全部插件与健康面 */
export function refreshPluginSurfaces(removedPluginId?: string): void {
  const removedPrefix = removedPluginId === undefined ? null : '/plugins/' + encodeURIComponent(removedPluginId);
  const isRemoved = (key: string): boolean => {
    if (removedPrefix === null) return false;
    const path = key.split('?')[0] ?? key;
    return path === removedPrefix || path.startsWith(removedPrefix + '/');
  };
  const isPluginHealth = (key: string): boolean => key.startsWith('/plugins/') && key.endsWith('/health');
  void mutate(
    (key: unknown) =>
      typeof key === 'string' &&
      !isRemoved(key) &&
      !isPluginHealth(key) &&
      (key === apiKeys.plugins ||
        key.startsWith('/plugins') ||
        key === apiKeys.hostHealth ||
        key === apiKeys.pluginHealthList ||
        key.startsWith('/observability')),
    undefined,
    { revalidate: true },
  );
}

/** 生命周期动作后按 1/3/10/18/25 秒做与顶部刷新按钮一致的全量刷新 */
export function scheduleSurfaceRefresh(removedPluginId?: string): void {
  if (typeof window === 'undefined') return;
  const scope = removedPluginId ?? '*';
  for (const timer of settleTimers.get(scope) ?? []) clearTimeout(timer);
  const timers = SETTLE_REFRESH_DELAYS.map((delay) =>
    setTimeout(() => {
      void refreshAllSurfaces(removedPluginId);
    }, delay),
  );
  settleTimers.set(scope, timers);
}

/** 受管重启后重新验证健康面 */
export function refreshHealthSurfaces(): void {
  void mutate(
    (key: unknown) =>
      typeof key === 'string' &&
      (key === apiKeys.hostHealth || key === apiKeys.pluginHealthList || key.startsWith('/plugins/')),
    undefined,
    { revalidate: true },
  );
}

/** 刷新待处理面板 */
export function refreshAttentionSurfaces(): void {
  void mutate(apiKeys.pendingRestarts);
  void mutate(apiKeys.pendingCleanup);
  void mutate(apiKeys.cleanupDeadLetters);
  void mutate(apiKeys.residue);
}
