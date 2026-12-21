import type { PluginRow } from '@/lib/api/schemas';
import { BUILTIN_WINDOW_IDS, isBuiltinWindowId } from '@/lib/app-window';
import { useAppWindows } from '@/stores/app-windows';

/** 根据最新插件列表同步已打开窗口 */
export function syncAppWindowsWithPlugins(items: readonly Pick<PluginRow, 'pluginId' | 'state'>[]): void {
  const rows = new Map(items.map((item) => [item.pluginId, item] as const));
  const state = useAppWindows.getState();
  for (const item of state.windows) {
    if (isBuiltinWindowId(item.pluginId)) continue;
    const row = rows.get(item.pluginId);
    if (row === undefined) {
      state.removeBounds(item.pluginId);
      state.closeApp(item.pluginId);
    } else if (row.state !== 'enabled') {
      state.closeApp(item.pluginId);
    }
  }
  const retain = new Set(rows.keys());
  for (const id of BUILTIN_WINDOW_IDS) retain.add(id);
  state.retainBounds(retain);
}
