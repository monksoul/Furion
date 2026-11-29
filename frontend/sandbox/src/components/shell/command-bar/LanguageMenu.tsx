'use client';

import { useTranslations } from 'next-intl';
import { Languages } from 'lucide-react';
import { DropdownMenu } from '@astryxdesign/core/DropdownMenu';
import { Icon } from '@astryxdesign/core/Icon';
import type { AppLocale } from '@/lib/constants';
import { switchLocale } from '@/lib/locale-switch';
import { languageOptions } from '@/components/shell/command-bar/menu-options';

/** 语言菜单属性。 */
export interface LanguageMenuProps {
  /** 当前语言。 */
  locale: AppLocale;
}

/**
 * 语言菜单
 *
 * 语言切换是整页导航；当前语言后面显示对勾。
 *
 * @param props.locale 当前语言
 */
export function LanguageMenu({ locale }: LanguageMenuProps) {
  const t = useTranslations('commandBar');
  const items = languageOptions(
    { zh: t('languageZh'), en: t('languageEn') },
    locale,
    (target) => switchLocale(locale, target)
  );
  return (
    <DropdownMenu
      button={{
        label: t('language'),
        isIconOnly: true,
        variant: 'ghost',
        size: 'sm',
        tooltip: t('language'),
        icon: <Icon icon={Languages} size="sm" />
      }}
      items={items}
    />
  );
}
