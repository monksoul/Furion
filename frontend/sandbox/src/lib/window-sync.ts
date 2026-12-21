import type { PluginRow } from '@/lib/api/schemas';
import { useAppWindows } from '@/stores/app-windows';

/** 根据最新插件列表同步已打开窗口 */
export function syncAppWindowsWithPlugins(items: readonly Pick<PluginRow, 'pluginId' | 'state'>[]): void {
  const rows = new Map(items.map((item) => [item.pluginId, item] as const));
  const state = useAppWindows.getState();
  for (const item of state.windows) {
    const row = rows.get(item.pluginId);
    if (row === undefined) {
      state.removeBounds(item.pluginId);
      state.closeApp(item.pluginId);
    } else if (row.state !== 'enabled') {
      state.closeApp(item.pluginId);
    }
  }
  state.retainBounds(new Set(rows.keys()));
}
