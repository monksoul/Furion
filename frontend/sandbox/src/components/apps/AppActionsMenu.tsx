'use client';

import { useTranslations } from 'next-intl';
import { ExternalLink, Eye, MoreHorizontal, RefreshCw } from 'lucide-react';
import { DropdownMenu, type DropdownMenuOption } from '@astryxdesign/core/DropdownMenu';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { goToQueryUrl } from '@/lib/query';

/** 应用更多操作菜单属性 */
export interface AppActionsMenuProps {
  /** 当前语言 */
  locale: string;
  /** 插件标识 */
  pluginId: string;
  /** 显示名称，用于菜单触发按钮的无障碍名称 */
  displayName: string;
  /** 应用前端地址；为空时禁用在新标签页打开 */
  appUrl: string | null;
  /** 刷新应用 */
  onRefresh: () => void;
}

/** 应用更多操作菜单：查看详情、刷新、在新标签页打开 */
export function AppActionsMenu({ locale, pluginId, displayName, appUrl, onRefresh }: AppActionsMenuProps) {
  const pluginsT = useTranslations('plugins');
  const common = useTranslations('common');
  const base = useAdminBase(locale);
  const detailsHref = consoleHref(base, locale, 'plugins?view=detail&id=' + encodeURIComponent(pluginId));

  const items: DropdownMenuOption[] = [
    {
      id: 'details',
      label: pluginsT('actions.viewDetail'),
      icon: <Icon icon={Eye} size="sm" />,
      href: detailsHref,
      onClick: (event) => {
        event.preventDefault();
        goToQueryUrl(detailsHref);
      },
    },
    {
      id: 'refresh',
      label: common('refresh'),
      icon: <Icon icon={RefreshCw} size="sm" />,
      onClick: onRefresh,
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
