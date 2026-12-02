'use client';

import { useTranslations } from 'next-intl';
import { SunMoon } from 'lucide-react';
import { DropdownMenu } from '@astryxdesign/core/DropdownMenu';
import { Icon } from '@astryxdesign/core/Icon';
import { usePreferences } from '@/stores/preferences';
import { themeOptions } from '@/components/shell/command-bar/menu-options';

/** 主题菜单，切换浅色、深色或跟随系统 */
export function ThemeMenu() {
  const t = useTranslations('commandBar');
  const theme = usePreferences((state) => state.theme);
  const setTheme = usePreferences((state) => state.setTheme);
  const items = themeOptions(
    { light: t('themeLight'), dark: t('themeDark'), system: t('themeSystem') },
    theme,
    setTheme
  );
  return (
    <DropdownMenu
      button={{
        label: t('theme'),
        isIconOnly: true,
        variant: 'ghost',
        size: 'sm',
        tooltip: t('theme'),
        icon: <Icon icon={SunMoon} size="sm" />
      }}
      items={items}
    />
  );
}
