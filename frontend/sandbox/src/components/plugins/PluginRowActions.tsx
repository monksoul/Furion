'use client';

import { useEffect, useState, type ReactNode } from 'react';
import { useTranslations } from 'next-intl';
import { ArrowUpCircle, Ban, Eye, MoreHorizontal, Play, RefreshCw, Settings2, Trash2 } from 'lucide-react';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { DropdownMenu, type DropdownMenuOption } from '@astryxdesign/core/DropdownMenu';
import { Icon } from '@astryxdesign/core/Icon';
import { IconButton } from '@astryxdesign/core/IconButton';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { SANDBOX_PLUGIN_ID } from '@/lib/constants';
import { readsHostConfiguration } from '@/lib/api/schemas';
import { usePendingRestarts } from '@/lib/api/hooks';
import { useTaskActions } from '@/lib/tasks/use-task-actions';
import { isActiveStatus, useTasks } from '@/stores/tasks';
import { useSession } from '@/stores/session';
import {
  isDestructiveAction,
  PLUGIN_ACTIONS,
  pluginActionLabelKey,
  pluginActionReasonKey,
  resolvePluginActions,
  type PluginActionKind,
} from '@/lib/plugin-actions';
import type { PluginRow } from '@/lib/api/schemas';

/** 行内菜单的动作 */
export type PluginRowAction = 'view' | 'configure' | PluginActionKind;

/** 破坏性动作 */
export type PluginDestructiveAction = 'disable' | 'reload' | 'uninstall';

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
  const canConfigure = capabilities?.settingsView === true && readsHostConfiguration(plugin.shape);
  if (canConfigure) {
    items.push({
      label: t('actions.configure'),
      icon: <Icon icon={Settings2} size="sm" />,
      onClick: (event) => {
        event.stopPropagation();
        onAction('configure');
      },
    });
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

/** 生命周期确认框属性 */
export interface PluginLifecycleConfirmProps {
  /** 目标插件 */
  plugin: { pluginId: string; name: string; system: boolean } | null;
  /** 依赖当前插件的插件标识，未知时为空 */
  dependents?: readonly string[];
  /** 依赖当前插件的系统插件标识，默认空 */
  systemDependents?: readonly string[];
  /** 待确认的破坏性动作 */
  action: PluginDestructiveAction | null;
  /** 关闭确认框 */
  onClose: () => void;
  /** 卸载提交后的回调 */
  onUninstalled?: () => void;
}

/** 生命周期确认框 */
export function PluginLifecycleConfirm({
  plugin,
  dependents,
  systemDependents,
  action,
  onClose,
  onUninstalled,
}: PluginLifecycleConfirmProps) {
  const t = useTranslations('plugins');
  const common = useTranslations('common');
  const { startLifecycle } = useTaskActions();
  const [removeData, setRemoveData] = useState(false);
  const [cascade, setCascade] = useState(false);

  useEffect(() => {
    setRemoveData(false);
    setCascade(false);
  }, [plugin?.pluginId, action]);

  if (plugin === null || action === null || !isDestructiveAction(action)) return null;

  const knownDependents = dependents ?? [];
  const cascadable = knownDependents.length > 0 && action !== 'reload';
  const cascadedSystemDependents = cascadable && cascade ? (systemDependents ?? []) : [];
  const needsSystemConfirm = plugin.system || cascadedSystemDependents.length > 0;
  const selfNote = plugin.pluginId === SANDBOX_PLUGIN_ID ? ' ' + t('confirm.selfOperationNote') : '';
  const systemNote = plugin.system
    ? ' ' + t('confirm.systemNote')
    : cascadedSystemDependents.length > 0
      ? ' ' + t('confirm.systemDependentsNote', { ids: cascadedSystemDependents.join(', ') })
      : '';
  const labels =
    action === 'disable'
      ? {
          title: t('confirm.disableTitle', { name: plugin.name }),
          description: t('confirm.disableDescription') + selfNote + systemNote,
          actionLabel: t('confirm.actionDisable'),
        }
      : action === 'reload'
        ? {
            title: t('confirm.reloadTitle', { name: plugin.name }),
            description:
              t('confirm.reloadDescription') +
              (knownDependents.length > 0 ? ' ' + t('confirm.reloadDependentsWarning') : '') +
              selfNote +
              systemNote,
            actionLabel: t('confirm.actionReload'),
          }
        : {
            title: t('confirm.uninstallTitle', { name: plugin.name }),
            description:
              t('confirm.uninstallDescription') + selfNote + systemNote + ' ' + t('confirm.uninstallNoCancel'),
            actionLabel: t('confirm.actionUninstall'),
          };

  const run = (): void => {
    const pendingAction = action;
    void startLifecycle(
      pendingAction,
      plugin,
      needsSystemConfirm,
      pendingAction === 'uninstall' ? onUninstalled : undefined,
      pendingAction === 'uninstall' ? removeData : false,
      cascadable ? cascade : false,
    );
    onClose();
  };

  const extraContent =
    cascadable || action === 'uninstall' ? (
      <VStack gap={3}>
        {cascadable ? (
          <VStack gap={2}>
            <Text type="label">{t('confirm.dependentsTitle')}</Text>
            <List hasDividers density="compact">
              {knownDependents.map((pluginId) => (
                <ListItem
                  key={pluginId}
                  label={
                    <Text type="code" maxLines={1}>
                      {pluginId}
                    </Text>
                  }
                />
              ))}
            </List>
            <CheckboxInput
              label={action === 'disable' ? t('confirm.cascadeDisableLabel') : t('confirm.cascadeUninstallLabel')}
              description={t('confirm.cascadeHint', { count: knownDependents.length })}
              value={cascade}
              onChange={setCascade}
            />
          </VStack>
        ) : null}
        {action === 'uninstall' ? (
          <CheckboxInput
            label={t('confirm.uninstallRemoveDataLabel')}
            description={t('confirm.uninstallRemoveDataHint')}
            value={removeData}
            onChange={setRemoveData}
          />
        ) : null}
      </VStack>
    ) : undefined;

  return (
    <ConfirmDialog
      isOpen
      onOpenChange={(open) => {
        if (!open) onClose();
      }}
      title={labels.title}
      description={labels.description}
      actionLabel={labels.actionLabel}
      onAction={run}
      cancelLabel={common('cancel')}
      tone={action === 'uninstall' ? 'danger' : 'primary'}
      requireMatch={needsSystemConfirm ? plugin.pluginId : undefined}
      extraContent={extraContent}
    />
  );
}
