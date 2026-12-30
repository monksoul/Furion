'use client';

import { useTranslations } from 'next-intl';
import { ArrowDown, ArrowUp, MoreHorizontal, Trash2 } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { DropdownMenu, type DropdownMenuOption } from '@astryxdesign/core/DropdownMenu';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { Token } from '@astryxdesign/core/Token';
import type { FrontendScriptItem } from '@/lib/api/schemas';
import type { PluginApp } from '@/lib/apps';

/** 脚本列表属性 */
export interface ScriptsListProps {
  /** 当前脚本清单 */
  items: readonly FrontendScriptItem[];
  /** 可用插件应用 */
  apps: readonly PluginApp[];
  /** 是否有编辑权限 */
  canManage: boolean;
  /** 是否正在提交 */
  isBusy: boolean;
  /** 打开脚本对话框 */
  onOpen: (index: number) => void;
  /** 移动脚本顺序 */
  onMove: (index: number, delta: number) => void;
  /** 请求删除脚本 */
  onRemove: (index: number) => void;
}

/** 脚本注入列表 */
export function ScriptsList({ items, apps, canManage, isBusy, onOpen, onMove, onRemove }: ScriptsListProps) {
  const t = useTranslations('runtime.scripts');

  const labelFor = (item: FrontendScriptItem, index: number): string => {
    const title = item.title?.trim() ?? '';
    return title.length > 0 ? title : t('itemTitle', { index: index + 1 });
  };

  const targetFor = (targetPluginId: string | null): string => {
    if (targetPluginId === null || targetPluginId.length === 0) return t('targetGlobal');
    const app = apps.find((entry) => entry.pluginId === targetPluginId);
    return app === undefined ? targetPluginId : app.name;
  };

  return (
    <List hasDividers edge="flush" density="balanced">
      {items.map((item, index) => {
        const label = labelFor(item, index);
        const menuItems: DropdownMenuOption[] = [
          {
            label: t('moveUp'),
            icon: <Icon icon={ArrowUp} size="sm" />,
            isDisabled: isBusy || index === 0,
            onClick: () => onMove(index, -1),
          },
          {
            label: t('moveDown'),
            icon: <Icon icon={ArrowDown} size="sm" />,
            isDisabled: isBusy || index === items.length - 1,
            onClick: () => onMove(index, 1),
          },
          { type: 'divider' },
          {
            label: t('remove'),
            icon: <Icon icon={Trash2} size="sm" />,
            variant: 'destructive',
            isDisabled: isBusy,
            onClick: () => onRemove(index),
          },
        ];
        return (
          <ListItem
            key={index}
            label={label}
            description={
              <HStack gap={2} vAlign="center" wrap="wrap">
                <Token size="sm" label={targetFor(item.targetPluginId)} />
                <Token size="sm" label={item.placement === 'head' ? t('placementHead') : t('placementBody')} />
                <Text type="supporting" color="secondary">
                  {t('size', { count: item.content.length })}
                </Text>
              </HStack>
            }
            endContent={
              <HStack gap={1} vAlign="center">
                <Button
                  label={canManage ? t('edit') : t('view')}
                  variant="ghost"
                  size="sm"
                  isDisabled={isBusy}
                  onClick={() => onOpen(index)}
                />
                {canManage ? (
                  <DropdownMenu
                    alignment="end"
                    items={menuItems}
                    renderTrigger={(triggerProps) => (
                      <IconButton
                        {...triggerProps}
                        label={t('moreFor', { name: label })}
                        tooltip={t('moreFor', { name: label })}
                        icon={<Icon icon={MoreHorizontal} size="sm" />}
                        variant="ghost"
                        size="sm"
                        isDisabled={isBusy}
                      />
                    )}
                  />
                ) : null}
              </HStack>
            }
          />
        );
      })}
    </List>
  );
}
