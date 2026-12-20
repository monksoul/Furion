'use client';

import { useTranslations } from 'next-intl';
import { Eye, ExternalLink, MoreHorizontal, RefreshCw } from 'lucide-react';
import { DropdownMenu, type DropdownMenuOption } from '@astryxdesign/core/DropdownMenu';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { consoleHref } from '@/lib/api/base';
import type { AppLocale } from '@/lib/constants';
import { refreshAppFrame } from '@/lib/apps';
import { useAdminBase } from '@/lib/location';
import { usePluginApps } from '@/hooks/use-plugin-apps';

/** 应用 iframe 更多操作菜单属性 */
export interface AppFrameMenuProps {
  /** 当前语言 */
  locale: AppLocale;
  /** 当前 iframe 打开的插件标识 */
  pluginId: string;
}

/** 应用 iframe 更多操作菜单 */
export function AppFrameMenu({ locale, pluginId }: AppFrameMenuProps) {
  const pluginsT = useTranslations('plugins');
  const common = useTranslations('common');
  const base = useAdminBase(locale);
  const { apps } = usePluginApps(true);
  const app = apps.find((item) => item.pluginId === pluginId);
  const displayName = app?.name ?? pluginId;
  const appUrl = app?.url ?? null;

  const items: DropdownMenuOption[] = [
    {
      id: 'details',
      label: pluginsT('actions.viewDetail'),
      icon: <Icon icon={Eye} size="sm" />,
      href: consoleHref(base, locale, 'plugins?view=detail&id=' + encodeURIComponent(pluginId)),
    },
    {
      id: 'refresh',
      label: common('refresh'),
      icon: <Icon icon={RefreshCw} size="sm" />,
      onClick: refreshAppFrame,
    },
    {
      id: 'open-in-new-tab',
      label: common('openInNewTab'),
      icon: <Icon icon={ExternalLink} size="sm" />,
      href: appUrl ?? undefined,
      target: '_blank',
      rel: 'noopener noreferrer',
      isDisabled: appUrl === null,
    },
  ];

  return (
    <DropdownMenu
      items={items}
      alignment="end"
      renderTrigger={(triggerProps) => (
        <IconButton
          {...triggerProps}
          label={pluginsT('actions.moreFor', { name: displayName })}
          tooltip={pluginsT('actions.more')}
          icon={<Icon icon={MoreHorizontal} size="sm" />}
          variant="ghost"
          size="sm"
        />
      )}
    />
  );
}
