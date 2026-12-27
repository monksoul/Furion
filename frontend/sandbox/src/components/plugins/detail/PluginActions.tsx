'use client';

import { useTranslations } from 'next-intl';
import { AppWindow, Braces, MoreHorizontal, Play, Settings2 } from 'lucide-react';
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
  type PluginActionMatrix,
} from '@/lib/plugin-actions';
import {
  PluginActionIcon,
  PluginLifecycleConfirm,
  type PluginDestructiveAction,
} from '@/components/plugins/PluginRowActions';
import type { PluginDetail } from '@/lib/api/schemas';

/** 详情动作条属性 */
export interface PluginActionsProps {
  /** 插件详情数据 */
  plugin: PluginDetail;
  /** 动作可用性矩阵 */
  matrix: PluginActionMatrix;
  /** 当前语言 */
  locale: string;
  /** 待确认的破坏性动作 */
  pending: PluginDestructiveAction | null;
  /** 待确认动作变化回调 */
  onPendingChange: (action: PluginDestructiveAction | null) => void;
  /** 依赖当前插件的系统插件标识，默认空 */
  systemDependents?: readonly string[];
  /** 在应用中打开的回调，不可用时为空 */
  onOpenApp?: (() => void) | null;
  /** 打开插件配置对话框的回调，不可用时为空 */
  onConfigure?: (() => void) | null;
  /** 打开插件清单对话框的回调，不可用时为空 */
  onViewManifest?: (() => void) | null;
}

/** 「更多」菜单里的动作 */
const MORE_ACTIONS: readonly PluginActionKind[] = ['reload', 'upgrade', 'uninstall'];

/** 详情页动作条 */
export function PluginActions({
  plugin,
  matrix,
  locale,
  pending,
  onPendingChange,
  systemDependents = [],
  onOpenApp = null,
  onConfigure = null,
  onViewManifest = null,
}: PluginActionsProps) {
  const t = useTranslations('plugins');
  const base = useAdminBase(locale);
  const { startLifecycle } = useTaskActions();
  const primary = primaryPluginAction(matrix);
  const target = {
    pluginId: plugin.identity.pluginId,
    name: plugin.identity.name,
    system: plugin.deployment.system,
  };
  const moreItems: DropdownMenuOption[] = [];
  if (onConfigure !== null) {
    moreItems.push({
      label: t('actions.configure'),
      icon: <Icon icon={Settings2} size="sm" />,
      onClick: onConfigure,
    });
    if (MORE_ACTIONS.some((action) => matrix[action].status !== 'hidden')) {
      moreItems.push({ type: 'divider' });
    }
  }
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
        goToQueryUrl(
          consoleHref(base, locale, 'plugins?view=upgrade&id=' + encodeURIComponent(plugin.identity.pluginId)),
        );
      },
    });
  }
  if (primary === null && moreItems.length === 0 && onOpenApp === null && onViewManifest === null) return null;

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
        {onOpenApp !== null ? (
          <Button
            label={t('actions.openInApp')}
            variant="primary"
            size="sm"
            icon={<Icon icon={AppWindow} size="sm" />}
            onClick={onOpenApp}
          />
        ) : null}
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
        {onViewManifest !== null ? (
          <Button
            label={t('actions.viewManifest')}
            variant="secondary"
            size="sm"
            icon={<Icon icon={Braces} size="sm" />}
            onClick={onViewManifest}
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
              size: 'sm',
            }}
          />
        ) : null}
      </HStack>
      <PluginLifecycleConfirm
        plugin={pending === null ? null : target}
        dependents={plugin.dependents}
        systemDependents={systemDependents}
        action={pending}
        onClose={() => onPendingChange(null)}
        onUninstalled={backToList}
      />
    </>
  );
}
