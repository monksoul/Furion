'use client';

import { create } from 'zustand';
import { createJSONStorage, persist } from 'zustand/middleware';
import { PREFERENCE_KEYS, type AppLocale } from '@/lib/constants';

/** 颜色模式偏好。 */
export type ThemeMode = 'light' | 'dark' | 'system';

/** 表格密度偏好。 */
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

/** 偏好持久化是尽力而为；存储不可用时仍保持本次会话内的状态。 */
function writePreference(key: string, value: string): void {
  if (typeof window === 'undefined') return;
  try {
    window.localStorage.setItem(key, value);
  } catch {
    // 存储不可用（隐私模式、配额）时只丢失跨会话记忆，不影响本次跳转。
  }
}

/**
 * 唯一语言偏好写入实现
 *
 * 根入口 `public/locale-redirect.js` 与 404 脚本只认 `furion.sandbox.locale`，
 * 这里直接写该键；语言本身由 URL 的 locale 段决定，不进 store。
 */
function applyLocalePreference(locale: AppLocale): void {
  writePreference(PREFERENCE_KEYS.locale, locale);
}

/** 记住语言偏好；根入口跳转与后续会话都依赖该键。 */
export function persistLocale(locale: AppLocale): void {
  if (typeof window === 'undefined') return;
  applyLocalePreference(locale);
}

/**
 * 操作者的本地偏好：主题、语言、导航折叠与表格密度。
 *
 * 持久化是尽力而为：存储不可用（隐私模式、配额）时只在本次会话生效，
 * 不影响任何功能。首屏主题由 `lib/theme-script` 在样式加载前先写入一次。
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
