'use client';

import type { PluginApp } from '@/lib/apps';
import { usePreferences } from '@/stores/preferences';
import { useAppWindows } from '@/stores/app-windows';

/** 按当前视窗模式打开应用 */
export function openApp(app: PluginApp | undefined, fallback: () => void): void {
  if (app !== undefined && app.url.length > 0 && usePreferences.getState().windowMode) {
    useAppWindows.getState().openApp(app);
    return;
  }
  fallback();
}
