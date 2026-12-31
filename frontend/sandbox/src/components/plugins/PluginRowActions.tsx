'use client';

import { type ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { ArrowUpCircle, Ban, Eye, MoreHorizontal, Play, RefreshCw, Trash2 } from 'lucide-react';
import { DropdownMenu, type DropdownMenuOption } from '@astryxdesign/core/DropdownMenu';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { usePendingRestarts } from '@/lib/api/hooks';
import { isActiveStatus, useTasks } from '@/stores/tasks';
import { useSession } from '@/stores/session';
import {
  PLUGIN_ACTIONS,
  pluginActionLabelKey,
  pluginActionReasonKey,
  resolvePluginActions,
  type PluginActionKind,
} from '@/lib/plugin-actions';
import type { PluginRow } from '@/lib/api/schemas';

/** 行内菜单的动作 */
export type PluginRowAction = 'view' | PluginActionKind;

/** 动作对应的图标 */
export function PluginActionIcon({ action }: { action: PluginActionKind }): ReactNode {
  switch (action) {
    case 'enable':
      return <Icon icon={Play} size="sm" />;
    case 'disable':
      return <Icon icon={Ban} size="sm" />;
    case 'reload':
      return <Icon icon={RefreshCw} size="sm" />;
    case 'upgrade':
      return <Icon icon={ArrowUpCircle} size="sm" />;
    default:
      return <Icon icon={Trash2} size="sm" />;
  }
}

/** 行内动作菜单属性 */
export interface PluginRowActionMenuProps {
  /** 列表行数据 */
  plugin: PluginRow;
  /** 选中菜单项后的回调 */
  onAction: (action: PluginRowAction) => void;
}

/** 行内动作菜单 */
export function PluginRowActionMenu({ plugin, onAction }: PluginRowActionMenuProps) {
  const t = useTranslations('plugins');
  const capabilities = useSession((state) => state.account?.capabilities);
  const isBusy = useTasks((state) =>
    state.tasks.some((task) => task.targetId === plugin.pluginId && isActiveStatus(task.status)),
  );
  const { data: restarts } = usePendingRestarts();
  const pendingRestart = (restarts ?? []).some((entry) => entry.pluginId === plugin.pluginId);
  const matrix = resolvePluginActions({
    state: plugin.state,
    source: plugin.source,
    system: plugin.system,
    capabilities: capabilities ?? null,
    isBusy,
    dependents: plugin.dependents,
    pendingRestart,
  });

  const items: DropdownMenuOption[] = [
    {
      label: t('actions.viewDetail'),
      icon: <Icon icon={Eye} size="sm" />,
      onClick: (event) => {
        event.stopPropagation();
        onAction('view');
      },
    },
  ];
  if (PLUGIN_ACTIONS.some((action) => matrix[action].status !== 'hidden')) {
    items.push({ type: 'divider' });
  }
  for (const action of PLUGIN_ACTIONS) {
    const state = matrix[action];
    if (state.status === 'hidden') continue;
    items.push({
      label: t(pluginActionLabelKey(action)),
      icon: <PluginActionIcon action={action} />,
      isDisabled: state.status === 'disabled',
      description: state.reason === null ? undefined : t(pluginActionReasonKey(state.reason)),
      variant: action === 'uninstall' ? 'destructive' : 'default',
      onClick: (event) => {
        event.stopPropagation();
        if (state.status !== 'available') return;
        onAction(action);
      },
    });
  }

  return (
    <DropdownMenu
      items={items}
      alignment="end"
      renderTrigger={(triggerProps) => (
        <IconButton
          {...triggerProps}
          label={t('actions.moreFor', { name: plugin.name })}
          icon={<Icon icon={MoreHorizontal} size="sm" />}
          variant="ghost"
          size="sm"
          onClickCapture={(event) => {
            event.stopPropagation();
            triggerProps.onClickCapture(event);
          }}
        />
      )}
    />
  );
}
