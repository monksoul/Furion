'use client';

import { create } from 'zustand';
import { createJSONStorage, persist } from 'zustand/middleware';
import type { PluginApp } from '@/lib/apps';

/** 应用窗口几何信息 */
export interface AppWindowBounds {
  /** 相对视口左边的位置 */
  x: number;
  /** 相对视口顶部的位置 */
  y: number;
  /** 窗口宽度 */
  width: number;
  /** 窗口高度 */
  height: number;
}

/** 最近打开的请求 */
export interface AppWindowOpenRequest {
  app: PluginApp;
  sequence: number;
}

/** 应用多窗口状态 */
interface AppWindowsState {
  /** 当前打开的应用窗口 */
  windows: PluginApp[];
  /** 最近获得焦点的窗口标识；全部失焦或关闭时为 null */
  activePluginId: string | null;
  /** 已最小化到 dock 的窗口标识 */
  minimizedPluginIds: string[];
  /** 最近的打开请求 */
  openRequest: AppWindowOpenRequest | null;
  /** 按插件标识记住的窗口位置与大小 */
  bounds: Record<string, AppWindowBounds>;
  /** 在视窗中打开应用；已打开时仅聚焦 */
  openApp: (app: PluginApp) => void;
  /** 更新当前获得焦点的窗口 */
  setActivePluginId: (pluginId: string | null) => void;
  /** 标记窗口已最小化 */
  markMinimized: (pluginId: string) => void;
  /** 标记窗口已还原或重新聚焦 */
  markRestored: (pluginId: string) => void;
  /** 记住窗口位置与大小 */
  saveBounds: (pluginId: string, bounds: AppWindowBounds) => void;
  /** 删除插件的窗口几何记录 */
  removeBounds: (pluginId: string) => void;
  /** 只保留仍存在的插件窗口几何记录 */
  retainBounds: (pluginIds: ReadonlySet<string>) => void;
  /** 关闭指定应用窗口 */
  closeApp: (pluginId: string) => void;
  /** 关闭全部窗口 */
  closeAll: () => void;
}

/** 应用多窗口状态 */
export const useAppWindows = create<AppWindowsState>()(
  persist(
    (set) => ({
      windows: [],
      activePluginId: null,
      minimizedPluginIds: [],
      openRequest: null,
      bounds: {},
      openApp: (app) =>
        set((state) => ({
          windows: state.windows.some((item) => item.pluginId === app.pluginId)
            ? state.windows
            : [...state.windows, app],
          activePluginId: app.pluginId,
          minimizedPluginIds: state.minimizedPluginIds.filter((id) => id !== app.pluginId),
          openRequest: { app, sequence: (state.openRequest?.sequence ?? 0) + 1 },
        })),
      setActivePluginId: (activePluginId) => set({ activePluginId }),
      markMinimized: (pluginId) =>
        set((state) => ({
          minimizedPluginIds: state.minimizedPluginIds.includes(pluginId)
            ? state.minimizedPluginIds
            : [...state.minimizedPluginIds, pluginId],
        })),
      markRestored: (pluginId) =>
        set((state) => {
          if (!state.minimizedPluginIds.includes(pluginId)) return state;
          return { minimizedPluginIds: state.minimizedPluginIds.filter((id) => id !== pluginId) };
        }),
      saveBounds: (pluginId, next) => set((state) => ({ bounds: { ...state.bounds, [pluginId]: next } })),
      removeBounds: (pluginId) =>
        set((state) => {
          if (!(pluginId in state.bounds)) return state;
          const { [pluginId]: _removed, ...rest } = state.bounds;
          return { bounds: rest };
        }),
      retainBounds: (pluginIds) =>
        set((state) => {
          const entries = Object.entries(state.bounds).filter(([pluginId]) => pluginIds.has(pluginId));
          if (entries.length === Object.keys(state.bounds).length) return state;
          return { bounds: Object.fromEntries(entries) };
        }),
      closeApp: (pluginId) =>
        set((state) => ({
          windows: state.windows.filter((item) => item.pluginId !== pluginId),
          activePluginId: state.activePluginId === pluginId ? null : state.activePluginId,
          minimizedPluginIds: state.minimizedPluginIds.filter((id) => id !== pluginId),
        })),
      closeAll: () => set({ windows: [], activePluginId: null, minimizedPluginIds: [], openRequest: null }),
    }),
    {
      name: 'furion.sandbox.app-windows',
      version: 1,
      storage: createJSONStorage(() => window.localStorage),
      skipHydration: true,
      partialize: (state) => ({ bounds: state.bounds }),
    },
  ),
);
