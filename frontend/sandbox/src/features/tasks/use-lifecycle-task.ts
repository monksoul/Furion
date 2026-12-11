'use client';

import { useCallback, useMemo, useRef } from 'react';
import { useTranslations } from 'next-intl';
import {
  clearPluginHealth,
  refreshAttentionSurfaces,
  refreshPluginSurfaces,
  scheduleSurfaceRefresh,
  useLifecycleMutation,
} from '@/lib/api/hooks';
import { buildLifecycleReceipt } from '@/lib/tasks/receipt';
import { lifecycleActionKey } from '@/lib/tasks/task-feedback';
import { useTasks } from '@/stores/tasks';
import { parseOperation, readEvidence, unconfirmedReceipt } from './receipt-runner';
import { applyFailure, applyReceipt, buildTaskRecord } from './task-updates';
import type { TaskNotifications } from './use-task-notifications';

/** 启用、禁用、重载与卸载动作 */
export interface LifecycleTaskActions {
  /** 执行一个生命周期动作并回读回执 */
  startLifecycle: (
    kind: 'enable' | 'disable' | 'reload' | 'uninstall',
    plugin: { pluginId: string; name: string; system: boolean },
    confirmSystem: boolean,
    onSuccess?: () => void,
    removeData?: boolean,
    cascade?: boolean,
  ) => Promise<void>;
}

/** 生命周期任务 */
export function useLifecycleTask(notifications: TaskNotifications): LifecycleTaskActions {
  const t = useTranslations('task');
  const { notifyFailure, notifyReceipt } = notifications;
  const lifecycle = useLifecycleMutation();
  const lifecycleRef = useRef(lifecycle.trigger);
  lifecycleRef.current = lifecycle.trigger;

  const startLifecycle = useCallback(
    async (
      kind: 'enable' | 'disable' | 'reload' | 'uninstall',
      plugin: { pluginId: string; name: string; system: boolean },
      confirmSystem: boolean,
      onSuccess?: () => void,
      removeData = false,
      cascade = false,
    ) => {
      const task = buildTaskRecord({
        kind,
        targetId: plugin.pluginId,
        targetLabel: plugin.name,
        status: 'running',
        stage: 'stage.' + kind,
        options:
          kind === 'uninstall'
            ? { confirmSystem, removeData, cascade }
            : kind === 'disable'
              ? { confirmSystem, cascade }
              : { confirmSystem },
      });
      useTasks.getState().add(task);
      const suffix = kind === 'enable' ? 'enable' : kind === 'disable' ? 'disable' : kind === 'reload' ? 'reload' : '';
      const path = 'plugins/' + encodeURIComponent(plugin.pluginId) + (suffix.length > 0 ? '/' + suffix : '');
      const confirmation =
        kind === 'enable'
          ? ''
          : '?confirmSystem=' +
            (confirmSystem ? 'true' : 'false') +
            (kind === 'uninstall' ? '&removeData=' + (removeData ? 'true' : 'false') : '') +
            (kind === 'disable' || kind === 'uninstall' ? '&cascade=' + (cascade ? 'true' : 'false') : '');
      try {
        const raw = await lifecycleRef.current({
          path: path + confirmation,
          method: kind === 'uninstall' ? 'DELETE' : 'POST',
        });
        const result = parseOperation(raw);
        useTasks.getState().patch(task.id, { stage: 'stage.verifying' });
        const evidence = await readEvidence(plugin.pluginId, null, kind !== 'uninstall');
        const receipt = evidence === null ? unconfirmedReceipt() : buildLifecycleReceipt(kind, evidence);
        applyReceipt(task.id, receipt, result);
        notifyReceipt(receipt, task.id);
        if (receipt.outcome === 'completed' || (kind === 'uninstall' && receipt.outcome !== 'failed')) onSuccess?.();
      } catch (error) {
        applyFailure(task.id, error, kind);
        notifyFailure(t(lifecycleActionKey(kind)), error, task.id);
      } finally {
        if (kind !== 'uninstall') await clearPluginHealth(plugin.pluginId);
        refreshPluginSurfaces(kind === 'uninstall' ? plugin.pluginId : undefined);
        refreshAttentionSurfaces();
        if (kind !== 'enable') scheduleSurfaceRefresh(kind === 'uninstall' ? plugin.pluginId : undefined);
      }
    },
    [notifyFailure, notifyReceipt, t],
  );

  return useMemo(() => ({ startLifecycle }), [startLifecycle]);
}
