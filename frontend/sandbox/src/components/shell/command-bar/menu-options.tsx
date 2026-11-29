'use client';

import { Check } from 'lucide-react';
import { Icon } from '@astryxdesign/core/Icon';
import type { DropdownMenuItemData } from '@astryxdesign/core/DropdownMenu';
import type { AppLocale } from '@/lib/constants';
import type { ThemeMode } from '@/stores/preferences';

/** 主题菜单的已翻译文案。 */
export interface ThemeLabels {
  /** 浅色。 */
  light: string;
  /** 深色。 */
  dark: string;
  /** 跟随系统。 */
  system: string;
}

/** 语言菜单的已翻译文案。 */
export interface LanguageLabels {
  /** 简体中文的自称。 */
  zh: string;
  /** English 的自称。 */
  en: string;
}

/** 当前选中项末尾的对勾。 */
const checked = <Icon icon={Check} size="sm" />;

/**
 * 主题菜单条目
 *
 * 三项对应 `light/dark/system`；当前模式后面显示对勾。
 *
 * @param labels 已翻译的主题文案
 * @param current 当前主题模式
 * @param onSelect 选择主题后的回调
 * @returns 下拉菜单条目
 */
export function themeOptions(labels: ThemeLabels, current: ThemeMode, onSelect: (mode: ThemeMode) => void): DropdownMenuItemData[] {
  const entry = (mode: ThemeMode, label: string): DropdownMenuItemData => ({
    id: 'theme-' + mode,
    label,
    endContent: current === mode ? checked : undefined,
    onClick: () => onSelect(mode)
  });
  return [
    entry('light', labels.light),
    entry('dark', labels.dark),
    entry('system', labels.system)
  ];
}

/**
 * 语言菜单条目
 *
 * 语言用各自的自称，不随界面语言翻译；当前语言后面显示对勾。
 *
 * @param labels 两种语言的自称
 * @param current 当前语言
 * @param onSelect 选择语言后的回调
 * @returns 下拉菜单条目
 */
export function languageOptions(labels: LanguageLabels, current: AppLocale, onSelect: (locale: AppLocale) => void): DropdownMenuItemData[] {
  const entry = (locale: AppLocale, label: string): DropdownMenuItemData => ({
    id: 'locale-' + locale,
    label,
    endContent: current === locale ? checked : undefined,
    onClick: () => onSelect(locale)
  });
  return [entry('zh-CN', labels.zh), entry('en', labels.en)];
}
