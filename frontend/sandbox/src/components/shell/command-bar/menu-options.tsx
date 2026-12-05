'use client';

import { Check } from 'lucide-react';
import { Icon } from '@astryxdesign/core/Icon';
import type { DropdownMenuItemData } from '@astryxdesign/core/DropdownMenu';
import type { AppLocale } from '@/lib/constants';

/** 语言菜单的已翻译文案 */
export interface LanguageLabels {
  /** 简体中文的自称 */
  zh: string;
  /** English 的自称 */
  en: string;
}

/** 当前选中项末尾的对勾 */
const checked = <Icon icon={Check} size="sm" />;

/** 生成语言菜单的两个条目 */
export function languageOptions(
  labels: LanguageLabels,
  current: AppLocale,
  onSelect: (locale: AppLocale) => void,
): DropdownMenuItemData[] {
  const entry = (locale: AppLocale, label: string): DropdownMenuItemData => ({
    id: 'locale-' + locale,
    label,
    endContent: current === locale ? checked : undefined,
    onClick: () => onSelect(locale),
  });
  return [entry('zh-CN', labels.zh), entry('en', labels.en)];
}
