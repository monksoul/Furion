'use client';

import { useEffect, useState, type ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { ArrowUpCircle, Ban, Eye, MoreHorizontal, Play, RefreshCw, Trash2 } from 'lucide-react';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { DropdownMenu, type DropdownMenuOption } from '@astryxdesign/core/DropdownMenu';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { useTaskActions } from '@/lib/tasks/use-task-actions';
import { isActiveStatus, useTasks } from '@/stores/tasks';
import { useSession } from '@/stores/session';
import {
  isDestructiveAction,
  PLUGIN_ACTIONS,
  pluginActionLabelKey,
  pluginActionReasonKey,
  resolvePluginActions,
  type PluginActionKind
} from '@/lib/plugin-actions';
import type { PluginRow } from '@/lib/api/schemas';

/** 行内菜单可发起的动作；查看详情不属于生命周期动作。 */
export type PluginRowAction = 'view' | PluginActionKind;

/** 需要确认框的破坏性动作。 */
export type PluginDestructiveAction = 'disable' | 'reload' | 'uninstall';

/**
 * 动作图标。
 *
 * 行内菜单与详情菜单共用同一套图标，两处外观保持一致。
 *
 * @param props.action 生命周期动作
 */
export function PluginActionIcon({ action }: { action: PluginActionKind }): ReactNode {
  switch (action) {
    case 'enable': return <Icon icon={Play} size="sm" />;
    case 'disable': return <Icon icon={Ban} size="sm" />;
    case 'reload': return <Icon icon={RefreshCw} size="sm" />;
    case 'upgrade': return <Icon icon={ArrowUpCircle} size="sm" />;
    default: return <Icon icon={Trash2} size="sm" />;
  }
}

/** 行内动作菜单属性。 */
export interface PluginRowActionMenuProps {
  /** 列表行数据。 */
  plugin: PluginRow;
  /** 选中菜单项后的回调。 */
  onAction: (action: PluginRowAction) => void;
}

/**
 * 行内动作菜单
 *
 * 图标按钮触发，任何宽度下都可用；菜单项按共享的动作矩阵显示或禁用，
 * 禁用项带一句原因。行内点击不冒泡到整行，行点击仍然进入详情。
 */
export function PluginRowActionMenu({ plugin, onAction }: PluginRowActionMenuProps) {
  const t = useTranslations('plugins');
  const capabilities = useSession((state) => state.account?.capabilities);
  const isBusy = useTasks((state) => state.tasks.some(
    (task) => task.targetId === plugin.pluginId && isActiveStatus(task.status)
  ));
  const matrix = resolvePluginActions({
    state: plugin.state,
    source: plugin.source,
    system: plugin.system,
    capabilities: capabilities ?? null,
    isBusy
  });

  const items: DropdownMenuOption[] = [
    {
      label: t('actions.viewDetail'),
      icon: <Icon icon={Eye} size="sm" />,
      onClick: (event) => {
        event.stopPropagation();
        onAction('view');
      }
    }
  ];
  for (const action of PLUGIN_ACTIONS) {
    const state = matrix[action];
    // 权限不足直接不渲染；禁用项保留原因，用户无需反复尝试必然失败的动作。
    if (state.status === 'hidden') continue;
    items.push({
      label: t(pluginActionLabelKey(action)),
      icon: <PluginActionIcon action={action} />,
      isDisabled: state.status === 'disabled',
      description: state.reason === null ? undefined : t(pluginActionReasonKey(state.reason)),
      variant: action === 'uninstall' ? 'destructive' : 'default',
      onClick: (event) => {
        event.stopPropagation();
        onAction(action);
      }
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
            // 行是进入详情的点击区域：菜单的任何点击都不触发整行动作。
            event.stopPropagation();
            triggerProps.onClickCapture(event);
          }}
        />
      )}
    />
  );
}

/** 生命周期确认框属性。 */
export interface PluginLifecycleConfirmProps {
  /** 目标插件；为空时关闭。 */
  plugin: { pluginId: string; name: string; system: boolean } | null;
  /** 待确认的破坏性动作；为空时关闭。 */
  action: PluginDestructiveAction | null;
  /** 关闭确认框。 */
  onClose: () => void;
  /** 卸载提交后的回调，例如详情页回到列表。 */
  onUninstalled?: () => void;
}

/**
 * 生命周期确认框
 *
 * 禁用、重载与卸载统一走这里：执行复用 `useLifecycleTask` 的任务与回执，
 * 不自行发请求。系统插件要求逐字输入插件标识，卸载可勾选同时删除数据目录。
 */
export function PluginLifecycleConfirm({ plugin, action, onClose, onUninstalled }: PluginLifecycleConfirmProps) {
  const t = useTranslations('plugins');
  const common = useTranslations('common');
  const { startLifecycle } = useTaskActions();
  const [removeData, setRemoveData] = useState(false);

  // 关闭后回到默认：不删除插件数据。
  useEffect(() => {
    if (plugin === null || action === null) setRemoveData(false);
  }, [plugin, action]);

  if (plugin === null || action === null || !isDestructiveAction(action)) return null;

  const isSystem = plugin.system;
  const systemNote = isSystem ? ' ' + t('confirm.systemNote') : '';
  const labels = action === 'disable'
    ? {
        title: t('confirm.disableTitle', { name: plugin.name }),
        description: t('confirm.disableDescription') + systemNote,
        actionLabel: t('confirm.actionDisable')
      }
    : action === 'reload'
      ? {
          title: t('confirm.reloadTitle', { name: plugin.name }),
          description: t('confirm.reloadDescription') + systemNote,
          actionLabel: t('confirm.actionReload')
        }
      : {
          title: t('confirm.uninstallTitle', { name: plugin.name }),
          description: t('confirm.uninstallDescription') + systemNote + ' ' + t('confirm.uninstallNoCancel'),
          actionLabel: t('confirm.actionUninstall')
        };

  const run = (): void => {
    const pendingAction = action;
    void startLifecycle(
      pendingAction,
      plugin,
      isSystem,
      pendingAction === 'uninstall' ? onUninstalled : undefined,
      pendingAction === 'uninstall' ? removeData : false
    );
    onClose();
  };

  return (
    <ConfirmDialog
      isOpen
      onOpenChange={(open) => { if (!open) onClose(); }}
      title={labels.title}
      description={labels.description}
      actionLabel={labels.actionLabel}
      onAction={run}
      cancelLabel={common('cancel')}
      tone={action === 'uninstall' ? 'danger' : 'primary'}
      requireMatch={isSystem ? plugin.pluginId : undefined}
      extraContent={action === 'uninstall' ? (
        <CheckboxInput
          label={t('confirm.uninstallRemoveDataLabel')}
          description={t('confirm.uninstallRemoveDataHint')}
          value={removeData}
          onChange={setRemoveData}
        />
      ) : undefined}
    />
  );
}
