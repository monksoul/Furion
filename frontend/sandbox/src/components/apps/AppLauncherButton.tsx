'use client';

import { useState } from 'react';
import { useTranslations } from 'next-intl';
import { AppWindow, LayoutGrid, SquareMinus, SquareX } from 'lucide-react';
import { Badge } from '@astryxdesign/core/Badge';
import { ClickableCard } from '@astryxdesign/core/ClickableCard';
import { ContextMenu, type ContextMenuOption } from '@astryxdesign/core/ContextMenu';
import { Grid } from '@astryxdesign/core/Grid';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { Popover } from '@astryxdesign/core/Popover';
import { StatusDot } from '@astryxdesign/core/StatusDot';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { menuLabel } from '@/hooks/use-app-settings';
import { PluginIcon } from '@/components/plugins/PluginRowItem';
import type { PluginApp } from '@/lib/apps';
import { useAppWindows } from '@/stores/app-windows';

/** 应用启动器按钮属性 */
export interface AppLauncherButtonProps {
  /** 可打开的应用，按设置顺序 */
  apps: readonly PluginApp[];
  /** 应用别名映射 */
  aliases: Readonly<Record<string, string>>;
  /** 最小化全部窗口 */
  onMinimizeAll: () => void;
  /** 关闭全部窗口 */
  onCloseAll: () => void;
  /** 打开全部已最小化窗口 */
  onOpenAll: () => void;
}

/** 窗口停靠栏内的应用启动器 */
export function AppLauncherButton({ apps, aliases, onMinimizeAll, onCloseAll, onOpenAll }: AppLauncherButtonProps) {
  const t = useTranslations('commandBar');
  const appsT = useTranslations('apps');
  const [isOpen, setIsOpen] = useState(false);
  const windows = useAppWindows((state) => state.windows);
  const minimizedPluginIds = useAppWindows((state) => state.minimizedPluginIds);
  const hasWindows = windows.length > 0;
  const allMinimized = hasWindows && windows.every((app) => minimizedPluginIds.includes(app.pluginId));
  const hasMinimized = windows.some((app) => minimizedPluginIds.includes(app.pluginId));
  const allOpened = apps.length > 0 && apps.every((app) => windows.some((item) => item.pluginId === app.pluginId));

  if (apps.length === 0) return null;

  const menuItems: ContextMenuOption[] = [
    {
      id: 'minimize-all',
      label: appsT('minimizeAllWindows'),
      icon: <Icon icon={SquareMinus} size="sm" />,
      isDisabled: !hasWindows || allMinimized,
      onClick: () => {
        setIsOpen(false);
        onMinimizeAll();
      },
    },
    {
      id: 'close-all',
      label: appsT('closeAllWindows'),
      icon: <Icon icon={SquareX} size="sm" />,
      isDisabled: !hasWindows,
      onClick: () => {
        setIsOpen(false);
        onCloseAll();
      },
    },
    {
      id: 'open-all',
      label: appsT('openAllWindows'),
      icon: <Icon icon={AppWindow} size="sm" />,
      isDisabled: allOpened && !hasMinimized,
      onClick: () => {
        setIsOpen(false);
        onOpenAll();
      },
    },
  ];

  return (
    <ContextMenu label={t('appLauncher')} presentation="adaptive" items={menuItems}>
      <Popover
        label={t('appLauncher')}
        placement="above"
        alignment="center"
        presentation="adaptive"
        width={328}
        padding={3}
        isOpen={isOpen}
        onOpenChange={setIsOpen}
        content={
          <VStack gap={3}>
            <HStack gap={2} vAlign="center">
              <Text type="large">{appsT('allApps')}</Text>
              <Badge variant="neutral" label={String(apps.length)} />
            </HStack>
            <Grid columns={{ minWidth: 96, max: 3, repeat: 'fill' }} gap={1}>
              {apps.map((app) => {
                const displayName = menuLabel(app, aliases);
                const isOpened = windows.some((item) => item.pluginId === app.pluginId);
                return (
                  <div key={app.pluginId} data-app-launcher-tile="">
                    <ClickableCard
                      label={appsT('openAppFor', { name: displayName })}
                      onClick={() => {
                        setIsOpen(false);
                        useAppWindows.getState().openApp(app);
                      }}
                      padding={2}
                      variant="transparent"
                      width={96}
                    >
                      <VStack gap={1.5} width="100%">
                        <HStack justify="center" width="100%">
                          <PluginIcon iconUrl={app.iconUrl} size={40} />
                        </HStack>
                        <Text type="label" maxLines={1} justify="center">
                          {displayName}
                        </Text>
                      </VStack>
                    </ClickableCard>
                    {isOpened ? (
                      <span data-app-launcher-badge="">
                        <StatusDot variant="accent" label={appsT('windowOpenBadge')} />
                      </span>
                    ) : null}
                  </div>
                );
              })}
            </Grid>
          </VStack>
        }
      >
        <IconButton
          label={t('appLauncher')}
          tooltip={t('appLauncher')}
          variant="primary"
          size="md"
          icon={<Icon icon={LayoutGrid} size="md" />}
        />
      </Popover>
    </ContextMenu>
  );
}
