'use client';

import { create } from 'zustand';
import { createJSONStorage, persist } from 'zustand/middleware';
import { PREFERENCE_KEYS, type AppLocale } from '@/lib/constants';

/** 颜色模式偏好 */
export type ThemeMode = 'light' | 'dark' | 'system';

/** 表格密度偏好 */
export type Density = 'compact' | 'balanced' | 'spacious';

/** 应用总览视图偏好 */
export type AppsView = 'grid' | 'compact';

interface PreferencesState {
  theme: ThemeMode;
  railCollapsed: boolean;
  density: Density;
  appsView: AppsView;
  windowMode: boolean;
  feedAllowUnsigned: boolean;
  feedConfirmSystem: boolean;
  setTheme: (theme: ThemeMode) => void;
  setRailCollapsed: (collapsed: boolean) => void;
  setDensity: (density: Density) => void;
  setAppsView: (view: AppsView) => void;
  setWindowMode: (enabled: boolean) => void;
  setFeedAllowUnsigned: (enabled: boolean) => void;
  setFeedConfirmSystem: (enabled: boolean) => void;
}

function applyRootTheme(theme: ThemeMode): void {
  if (typeof document === 'undefined') return;
  if (theme === 'system') document.documentElement.removeAttribute('data-theme');
  else document.documentElement.setAttribute('data-theme', theme);
  writePreference(PREFERENCE_KEYS.theme, theme);
}

/** 偏好持久化尽力而为 */
function writePreference(key: string, value: string): void {
  if (typeof window === 'undefined') return;
  try {
    window.localStorage.setItem(key, value);
  } catch {
    void 0;
  }
}

/** 写入语言偏好 */
function applyLocalePreference(locale: AppLocale): void {
  writePreference(PREFERENCE_KEYS.locale, locale);
}

/** 记住语言偏好 */
export function persistLocale(locale: AppLocale): void {
  if (typeof window === 'undefined') return;
  applyLocalePreference(locale);
}

/** 操作者的本地偏好 */
export const usePreferences = create<PreferencesState>()(
  persist(
    (set) => ({
      theme: 'system',
      railCollapsed: true,
      density: 'balanced',
      appsView: 'grid',
      windowMode: true,
      feedAllowUnsigned: false,
      feedConfirmSystem: false,
      setTheme: (theme) => {
        applyRootTheme(theme);
        set({ theme });
      },
      setRailCollapsed: (railCollapsed) => set({ railCollapsed }),
      setDensity: (density) => set({ density }),
      setAppsView: (appsView) => set({ appsView }),
      setWindowMode: (windowMode) => set({ windowMode }),
      setFeedAllowUnsigned: (feedAllowUnsigned) => set({ feedAllowUnsigned }),
      setFeedConfirmSystem: (feedConfirmSystem) => set({ feedConfirmSystem }),
    }),
    {
      name: 'furion.sandbox.preferences',
      version: 1,
      storage: createJSONStorage(() => window.localStorage),
      skipHydration: true,
      partialize: (state) => ({
        theme: state.theme,
        railCollapsed: state.railCollapsed,
        density: state.density,
        appsView: state.appsView,
        windowMode: state.windowMode,
        feedAllowUnsigned: state.feedAllowUnsigned,
        feedConfirmSystem: state.feedConfirmSystem,
      }),
    },
  ),
);
