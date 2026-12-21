'use client';

import type { PluginApp } from '@/lib/apps';
import { usePreferences } from '@/stores/preferences';
import { useAppWindows } from '@/stores/app-windows';

/** 资源监控内置窗口的唯一标识 */
export const RUNTIME_MONITOR_WINDOW_ID = 'furion.runtime-monitor';

/** 安装插件内置窗口的唯一标识 */
export const PLUGIN_INSTALL_WINDOW_ID = 'furion.plugin-install';

/** 观测日志内置窗口的唯一标识 */
export const OBSERVE_LOGS_WINDOW_ID = 'furion.observe-logs';

/** 所有内置窗口标识 */
export const BUILTIN_WINDOW_IDS: ReadonlySet<string> = new Set([
  RUNTIME_MONITOR_WINDOW_ID,
  PLUGIN_INSTALL_WINDOW_ID,
  OBSERVE_LOGS_WINDOW_ID,
]);

/** 判断是否为内置窗口 */
export function isBuiltinWindowId(pluginId: string): boolean {
  return BUILTIN_WINDOW_IDS.has(pluginId);
}

/** 创建内置窗口的应用描述 */
function createBuiltinWindowApp(pluginId: string, name: string): PluginApp {
  return {
    pluginId,
    name,
    version: '',
    iconUrl: null,
    installedAtUtc: null,
    url: '',
  };
}

/** 创建资源监控窗口的应用描述 */
export function createRuntimeMonitorApp(name: string): PluginApp {
  return createBuiltinWindowApp(RUNTIME_MONITOR_WINDOW_ID, name);
}

/** 创建安装插件窗口的应用描述 */
export function createPluginInstallApp(name: string): PluginApp {
  return createBuiltinWindowApp(PLUGIN_INSTALL_WINDOW_ID, name);
}

/** 创建观测日志窗口的应用描述 */
export function createObserveLogsApp(name: string): PluginApp {
  return createBuiltinWindowApp(OBSERVE_LOGS_WINDOW_ID, name);
}

/** 在窗口中打开宿主资源监控 */
export function openRuntimeMonitorWindow(name: string): void {
  useAppWindows.getState().openApp(createRuntimeMonitorApp(name));
}

/** 在窗口中打开插件安装 */
export function openPluginInstallWindow(name: string): void {
  useAppWindows.getState().openApp(createPluginInstallApp(name));
}

/** 在窗口中打开观测日志 */
export function openObserveLogsWindow(name: string): void {
  useAppWindows.getState().openApp(createObserveLogsApp(name));
}

/** 按当前视窗模式打开应用 */
export function openApp(app: PluginApp | undefined, fallback: () => void): void {
  if (app !== undefined && app.url.length > 0 && usePreferences.getState().windowMode) {
    useAppWindows.getState().openApp(app);
    return;
  }
  fallback();
}
