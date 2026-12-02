'use client';

import { useTranslations } from 'next-intl';
import { CircleHelp, LogOut, RefreshCw, UserRound } from 'lucide-react';
import { Avatar } from '@astryxdesign/core/Avatar';
import { DropdownMenu, type DropdownMenuOption } from '@astryxdesign/core/DropdownMenu';
import { Icon } from '@astryxdesign/core/Icon';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { switchLocale } from '@/lib/locale-switch';
import { signOut } from '@/lib/auth/sign-out';
import type { AppLocale } from '@/lib/constants';
import { usePreferences } from '@/stores/preferences';
import { useFullRefresh } from '@/components/shell/use-full-refresh';
import { languageOptions, themeOptions } from '@/components/shell/command-bar/menu-options';

/** 账户菜单属性 */
export interface UserMenuProps {
  /** 当前语言 */
  locale: AppLocale;
  /** 用户展示名 */
  displayName: string;
  /** 是否收进窄屏菜单 */
  isCompact: boolean;
  /** 打开快捷键帮助 */
  onOpenShortcuts: () => void;
}

/** 账户菜单，提供帮助、账户、退出，窄屏时另有主题、语言与刷新 */
export function UserMenu({ locale, displayName, isCompact, onOpenShortcuts }: UserMenuProps) {
  const t = useTranslations('commandBar');
  const shortcuts = useTranslations('shortcuts');
  const common = useTranslations('common');
  const base = useAdminBase(locale);
  const { isRefreshing, refreshAll } = useFullRefresh();
  const theme = usePreferences((state) => state.theme);
  const setTheme = usePreferences((state) => state.setTheme);
  const loginUrl = consoleHref(base, locale, 'login');

  const leave = (): void => {
    void signOut().finally(() => {
      window.location.assign(loginUrl);
    });
  };

  const items: DropdownMenuOption[] = [
    {
      id: 'shortcuts',
      label: shortcuts('title'),
      icon: <Icon icon={CircleHelp} size="sm" />,
      onClick: onOpenShortcuts
    }
  ];

  if (isCompact) {
    items.push({
      id: 'refresh',
      label: isRefreshing ? common('refreshing') : common('refresh'),
      icon: <Icon icon={RefreshCw} size="sm" />,
      isDisabled: isRefreshing,
      onClick: refreshAll
    });
    items.push({
      type: 'section',
      title: t('theme'),
      items: themeOptions(
        { light: t('themeLight'), dark: t('themeDark'), system: t('themeSystem') },
        theme,
        setTheme
      )
    });
    items.push({
      type: 'section',
      title: t('language'),
      items: languageOptions(
        { zh: t('languageZh'), en: t('languageEn') },
        locale,
        (target) => switchLocale(locale, target)
      )
    });
  }

  items.push({ type: 'divider' });
  items.push({
    id: 'account',
    label: t('userMenu'),
    icon: <Icon icon={UserRound} size="sm" />,
    href: consoleHref(base, locale, 'account')
  });
  items.push({
    id: 'sign-out',
    label: t('signOut'),
    icon: <Icon icon={LogOut} size="sm" />,
    variant: 'destructive',
    onClick: leave
  });

  return (
    <DropdownMenu
      button={{
        label: displayName,
        isIconOnly: isCompact,
        variant: 'ghost',
        size: 'sm',
        tooltip: t('userMenu'),
        icon: <Avatar name={displayName} size="xsm" />
      }}
      items={items}
    />
  );
}
