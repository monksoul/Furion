'use client';

import { useTranslations } from 'next-intl';
import { MoreHorizontal, Play } from 'lucide-react';
import { Button } from '@astryxdesign/core/Button';
import { DropdownMenu, type DropdownMenuOption } from '@astryxdesign/core/DropdownMenu';
import { HStack } from '@astryxdesign/core/HStack';
import { Icon } from '@astryxdesign/core/Icon';
import { consoleHref } from '@/lib/api/base';
import { useAdminBase } from '@/lib/location';
import { goToQueryUrl, writeQuery } from '@/lib/query';
import { useTaskActions } from '@/lib/tasks/use-task-actions';
import {
  isDestructiveAction,
  primaryPluginAction,
  pluginActionLabelKey,
  pluginActionReasonKey,
  type PluginActionKind,
  type PluginActionMatrix
} from '@/lib/plugin-actions';
import {
  PluginActionIcon,
  PluginLifecycleConfirm,
  type PluginDestructiveAction
} from '@/components/plugins/PluginRowActions';
import type { PluginDetail } from '@/lib/api/schemas';

/** 详情动作条属性。 */
export interface PluginActionsProps {
  /** 插件详情数据。 */
  plugin: PluginDetail;
  /** 由共享判定得到的动作矩阵。 */
  matrix: PluginActionMatrix;
  /** 当前语言。 */
  locale: string;
  /** 待确认的破坏性动作，由本组件或 URL 动作写入。 */
  pending: PluginDestructiveAction | null;
  /** 待确认动作变化回调。 */
  onPendingChange: (action: PluginDestructiveAction | null) => void;
}

/** 详情页「更多」菜单包含的动作，顺序固定。 */
const MORE_ACTIONS: readonly PluginActionKind[] = ['reload', 'upgrade', 'uninstall'];

/**
 * 详情页动作条
 *
 * 头部只放一个主操作：启用或禁用中当前可用的那个；重载、升级与卸载收进
 * 「更多」菜单。权限不足的动作不渲染，状态或来源不允许的显示为禁用项并给出原因。
 * 破坏性动作统一走确认框，执行复用生命周期任务与回执。
 */
export function PluginActions({ plugin, matrix, locale, pending, onPendingChange }: PluginActionsProps) {
  const t = useTranslations('plugins');
  const base = useAdminBase(locale);
  const { startLifecycle } = useTaskActions();
  const primary = primaryPluginAction(matrix);
  const target = { pluginId: plugin.identity.pluginId, name: plugin.identity.name, system: plugin.deployment.system };
  const moreItems: DropdownMenuOption[] = [];
  for (const action of MORE_ACTIONS) {
    const state = matrix[action];
    if (state.status === 'hidden') continue;
    moreItems.push({
      label: t(pluginActionLabelKey(action)),
      icon: <PluginActionIcon action={action} />,
      isDisabled: state.status === 'disabled',
      description: state.reason === null ? undefined : t(pluginActionReasonKey(state.reason)),
      variant: action === 'uninstall' ? 'destructive' : 'default',
      onClick: () => {
        if (state.status !== 'available') return;
        if (isDestructiveAction(action)) {
          onPendingChange(action);
          return;
        }
        goToQueryUrl(consoleHref(base, locale, 'plugins?view=upgrade&id=' + encodeURIComponent(plugin.identity.pluginId)));
      }
    });
  }
  if (primary === null && moreItems.length === 0) return null;

  const backToList = (): void => {
    writeQuery((next) => {
      next.set('view', 'list');
      next.delete('id');
      next.delete('action');
    }, 'push');
  };

  return (
    <>
      <HStack gap={2} vAlign="center" wrap="wrap">
        {primary === 'enable' ? (
          <Button
            label={t('actions.enable')}
            variant="primary"
            size="sm"
            icon={<Icon icon={Play} size="sm" />}
            onClick={() => void startLifecycle('enable', target, false)}
          />
        ) : null}
        {primary === 'disable' ? (
          <Button
            label={t('actions.disable')}
            variant="secondary"
            size="sm"
            onClick={() => onPendingChange('disable')}
          />
        ) : null}
        {moreItems.length > 0 ? (
          <DropdownMenu
            items={moreItems}
            placement="below"
            alignment="end"
            button={{
              label: t('actions.more'),
              icon: <Icon icon={MoreHorizontal} size="sm" />,
              variant: 'secondary',
              size: 'sm'
            }}
          />
        ) : null}
      </HStack>
      <PluginLifecycleConfirm
        plugin={pending === null ? null : target}
        action={pending}
        onClose={() => onPendingChange(null)}
        onUninstalled={backToList}
      />
    </>
  );
}
