'use client';

import { create } from 'zustand';
import { createJSONStorage, persist } from 'zustand/middleware';
import { PREFERENCE_KEYS, type AppLocale } from '@/lib/constants';

/** 颜色模式偏好 */
export type ThemeMode = 'light' | 'dark' | 'system';

/** 表格密度偏好 */
export type Density = 'compact' | 'balanced' | 'spacious';

interface PreferencesState {
  theme: ThemeMode;
  railCollapsed: boolean;
  density: Density;
  setTheme: (theme: ThemeMode) => void;
  setRailCollapsed: (collapsed: boolean) => void;
  setDensity: (density: Density) => void;
}

function applyRootTheme(theme: ThemeMode): void {
  if (typeof document === 'undefined') return;
  if (theme === 'system') document.documentElement.removeAttribute('data-theme');
  else document.documentElement.setAttribute('data-theme', theme);
  writePreference(PREFERENCE_KEYS.theme, theme);
}

/** 偏好持久化尽力而为；存储不可用时只影响本次会话 */
function writePreference(key: string, value: string): void {
  if (typeof window === 'undefined') return;
  try {
    window.localStorage.setItem(key, value);
  } catch {
    // 存储不可用时只丢失跨会话记忆
  }
}

/**
 * 写入语言偏好
 *
 * 根入口与 404 脚本只认 `furion.sandbox.locale`；语言由 URL 的 locale 段决定
 */
function applyLocalePreference(locale: AppLocale): void {
  writePreference(PREFERENCE_KEYS.locale, locale);
}

/** 记住语言偏好 */
export function persistLocale(locale: AppLocale): void {
  if (typeof window === 'undefined') return;
  applyLocalePreference(locale);
}

/**
 * 操作者的本地偏好：主题、导航折叠与表格密度
 */
export const usePreferences = create<PreferencesState>()(
  persist(
    (set) => ({
      theme: 'system',
      railCollapsed: false,
      density: 'balanced',
      setTheme: (theme) => {
        applyRootTheme(theme);
        set({ theme });
      },
      setRailCollapsed: (railCollapsed) => set({ railCollapsed }),
      setDensity: (density) => set({ density })
    }),
    {
      name: 'furion.sandbox.preferences',
      version: 1,
      storage: createJSONStorage(() => window.localStorage),
      skipHydration: true,
      partialize: (state) => ({
        theme: state.theme,
        railCollapsed: state.railCollapsed,
        density: state.density
      }),
    }
  )
);
