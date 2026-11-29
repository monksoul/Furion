import { mutate } from 'swr';
import { apiKeys } from '@/lib/api/keys';

/** 生命周期变更后清掉指定插件的健康缓存，禁用后不再显示旧健康。 */
export async function clearPluginHealth(id: string): Promise<void> {
  await mutate(apiKeys.pluginHealth(id), undefined, { revalidate: false });
}

/** 生命周期变更后重新验证全部插件与健康面；卸载项本身不再请求。 */
export function refreshPluginSurfaces(removedPluginId?: string): void {
  const removedPrefix = removedPluginId === undefined ? null : '/plugins/' + encodeURIComponent(removedPluginId);
  const isRemoved = (key: string): boolean => {
    if (removedPrefix === null) return false;
    const path = key.split('?')[0] ?? key;
    return path === removedPrefix || path.startsWith(removedPrefix + '/');
  };
  // 单插件的 /health 只在刷新时重新检查：生命周期后立即重取会在插件已停止时得到 404。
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
    { revalidate: true }
  );
}

/** 受管重启后重新验证健康面。 */
export function refreshHealthSurfaces(): void {
  void mutate(
    (key: unknown) => typeof key === 'string' && (key === apiKeys.hostHealth || key === apiKeys.pluginHealthList || key.startsWith('/plugins/')),
    undefined,
    { revalidate: true }
  );
}

/** 升级成功后立即刷新待处理面板，让待重启原因当场可见。 */
export function refreshAttentionSurfaces(): void {
  void mutate(apiKeys.pendingRestarts);
  void mutate(apiKeys.pendingCleanup);
  void mutate(apiKeys.cleanupDeadLetters);
  void mutate(apiKeys.residue);
}
