'use client';

import { useTranslations } from 'next-intl';
import { CircleX, Eye, RefreshCw, SquareMinus, SquareX, X } from 'lucide-react';
import { Card } from '@astryxdesign/core/Card';
import { ContextMenu, type ContextMenuOption } from '@astryxdesign/core/ContextMenu';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { PluginIcon } from '@/components/plugins/PluginRowItem';
import { menuLabel } from '@/hooks/use-app-settings';
import { isBuiltinWindowId } from '@/lib/app-window';
import type { PluginApp } from '@/lib/apps';

/** 应用窗口底部 dock 属性 */
export interface AppWindowDockProps {
  /** 已打开的应用窗口 */
  windows: readonly PluginApp[];
  /** 应用别名映射 */
  aliases: Readonly<Record<string, string>>;
  /** 当前聚焦的窗口标识 */
  activePluginId: string | null;
  /** 已最小化的窗口标识 */
  minimizedPluginIds: readonly string[];
  /** 点击 dock 图标 */
  onSelect: (pluginId: string) => void;
  /** 查看插件详情 */
  onViewDetails: (pluginId: string) => void;
  /** 刷新指定窗口 */
  onRefresh: (pluginId: string) => void;
  /** 关闭指定窗口 */
  onClose: (pluginId: string) => void;
  /** 关闭除指定窗口外的其他窗口 */
  onCloseOthers: (pluginId: string) => void;
  /** 关闭全部窗口 */
  onCloseAll: () => void;
  /** 最小化全部窗口 */
  onMinimizeAll: () => void;
}

/** 应用窗口底部浮动 dock：显示已打开窗口图标，点击最小化、还原或聚焦，右键打开操作菜单 */
export function AppWindowDock({
  windows,
  aliases,
  activePluginId,
  minimizedPluginIds,
  onSelect,
  onViewDetails,
  onRefresh,
  onClose,
  onCloseOthers,
  onCloseAll,
  onMinimizeAll,
}: AppWindowDockProps) {
  const t = useTranslations('apps');
  const pluginsT = useTranslations('plugins');
  const common = useTranslations('common');
  const allMinimized = windows.length > 0 && windows.every((app) => minimizedPluginIds.includes(app.pluginId));
  return (
    <div data-app-window-dock="" role="toolbar" aria-label={t('windowDockLabel')}>
      <Card elevation="high" padding={2}>
        <HStack gap={1} vAlign="center" wrap="nowrap">
          {windows.map((app) => {
            const isMinimized = minimizedPluginIds.includes(app.pluginId);
            const isActive = activePluginId === app.pluginId && !isMinimized;
            const displayName = menuLabel(app, aliases);
            const builtin = isBuiltinWindowId(app.pluginId);
            const label = isMinimized
              ? t('restoreWindowFor', { name: displayName })
              : isActive
                ? t('minimizeWindowFor', { name: displayName })
                : t('focusWindowFor', { name: displayName });
            const items: ContextMenuOption[] = [];
            if (!builtin) {
              items.push(
                {
                  id: 'details',
                  label: pluginsT('actions.viewDetail'),
                  icon: <Icon icon={Eye} size="sm" />,
                  onClick: () => onViewDetails(app.pluginId),
                },
                {
                  id: 'refresh',
                  label: common('refresh'),
                  icon: <Icon icon={RefreshCw} size="sm" />,
                  onClick: () => onRefresh(app.pluginId),
                },
                { type: 'divider' },
              );
            }
            items.push(
              {
                id: 'minimize-all',
                label: t('minimizeAllWindows'),
                icon: <Icon icon={SquareMinus} size="sm" />,
                isDisabled: allMinimized,
                onClick: onMinimizeAll,
              },
              {
                id: 'close',
                label: common('close'),
                icon: <Icon icon={X} size="sm" />,
                onClick: () => onClose(app.pluginId),
              },
              {
                id: 'close-others',
                label: t('closeOtherWindows'),
                icon: <Icon icon={CircleX} size="sm" />,
                isDisabled: windows.length <= 1,
                onClick: () => onCloseOthers(app.pluginId),
              },
              {
                id: 'close-all',
                label: t('closeAllWindows'),
                icon: <Icon icon={SquareX} size="sm" />,
                onClick: onCloseAll,
              },
            );
            return (
              <ContextMenu key={app.pluginId} label={displayName} presentation="adaptive" items={items}>
                <IconButton
                  label={label}
                  tooltip={displayName}
                  icon={<PluginIcon iconUrl={app.iconUrl} size={24} />}
                  variant={isActive ? 'secondary' : 'ghost'}
                  size="md"
                  onClick={() => onSelect(app.pluginId)}
                />
              </ContextMenu>
            );
          })}
        </HStack>
      </Card>
    </div>
  );
}
