'use client';

import { useEffect, useState } from 'react';
import { useTranslations } from 'next-intl';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { List, ListItem } from '@astryxdesign/core/List';
import { Text } from '@astryxdesign/core/Text';
import { VStack } from '@astryxdesign/core/VStack';
import { ConfirmDialog } from '@/components/common/ConfirmDialog';
import { SANDBOX_PLUGIN_ID } from '@/lib/constants';
import { useTaskActions } from '@/lib/tasks/use-task-actions';
import { isDestructiveAction } from '@/lib/plugin-actions';
import { useSession } from '@/stores/session';

/** 破坏性动作 */
export type PluginDestructiveAction = 'disable' | 'reload' | 'uninstall';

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
  const capabilities = useSession((state) => state.account?.capabilities);
  const canTrustSystem = capabilities?.pluginsTrust === true || capabilities?.pluginsManage === true;
  const [removeData, setRemoveData] = useState(false);
  const [cascade, setCascade] = useState(false);

  useEffect(() => {
    setRemoveData(false);
    setCascade(false);
  }, [plugin?.pluginId, action]);

  if (plugin === null || action === null || !isDestructiveAction(action)) return null;

  const knownDependents = dependents ?? [];
  const systemDependentsList = systemDependents ?? [];
  const cascadable = knownDependents.length > 0 && action !== 'reload';
  const cascadeBlocked = cascadable && systemDependentsList.length > 0 && !canTrustSystem;
  const cascadedSystemDependents = cascadable && cascade && !cascadeBlocked ? systemDependentsList : [];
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
      cascadable && !cascadeBlocked ? cascade : false,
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
              description={
                cascadeBlocked
                  ? t('confirm.cascadeSystemPermission')
                  : t('confirm.cascadeHint', { count: knownDependents.length })
              }
              value={cascadeBlocked ? false : cascade}
              onChange={(next) => {
                if (!cascadeBlocked) setCascade(next);
              }}
              isDisabled={cascadeBlocked}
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
