'use client';

import { useCallback, useMemo, useRef } from 'react';
import { useTranslations } from 'next-intl';
import {
  clearPluginHealth,
  refreshAttentionSurfaces,
  refreshPluginSurfaces,
  useLifecycleMutation
} from '@/lib/api/hooks';
import { buildLifecycleReceipt } from '@/lib/tasks/receipt';
import { lifecycleActionKey } from '@/lib/tasks/task-feedback';
import { useTasks } from '@/stores/tasks';
import { parseOperation, readEvidence, unconfirmedReceipt } from './receipt-runner';
import { applyFailure, applyReceipt, buildTaskRecord } from './task-updates';
import type { TaskNotifications } from './use-task-notifications';

/** 启用、禁用、重载与卸载动作。 */
export interface LifecycleTaskActions {
  /** 执行一个生命周期动作并回读回执。 */
  startLifecycle: (
    kind: 'enable' | 'disable' | 'reload' | 'uninstall',
    plugin: { pluginId: string; name: string; system: boolean },
    confirmSystem: boolean,
    onSuccess?: () => void,
    removeData?: boolean
  ) => Promise<void>;
}

/**
 * 生命周期任务：启用、禁用、重载与卸载。
 *
 * 请求成功后回读插件状态与待处理台账再定结论；
 * 卸载的回执可能只是“已提交、待重启或待清理”，不能显示清理完成。
 *
 * @param notifications 共享的失败与回执提示
 * @returns 引用稳定的生命周期动作
 */
export function useLifecycleTask(notifications: TaskNotifications): LifecycleTaskActions {
  const t = useTranslations('task');
  const { notifyFailure, notifyReceipt } = notifications;
  const lifecycle = useLifecycleMutation();
  const lifecycleRef = useRef(lifecycle.trigger);
  lifecycleRef.current = lifecycle.trigger;

  /**
   * 执行启用、禁用、重载或卸载任务。
   *
   * @param kind 生命周期动作
   * @param plugin 目标插件
   * @param confirmSystem 是否已确认系统插件
   * @param onSuccess 成功后的回调
   * @param removeData 卸载时是否删除插件数据，默认 false
   */
  const startLifecycle = useCallback(
    async (kind: 'enable' | 'disable' | 'reload' | 'uninstall', plugin: { pluginId: string; name: string; system: boolean }, confirmSystem: boolean, onSuccess?: () => void, removeData = false) => {
      const task = buildTaskRecord({
        kind,
        targetId: plugin.pluginId,
        targetLabel: plugin.name,
        status: 'running',
        stage: 'stage.' + kind,
        options: kind === 'uninstall' ? { confirmSystem, removeData } : { confirmSystem }
      });
      useTasks.getState().add(task);
      const suffix = kind === 'enable' ? 'enable' : kind === 'disable' ? 'disable' : kind === 'reload' ? 'reload' : '';
      const path = 'plugins/' + encodeURIComponent(plugin.pluginId) + (suffix.length > 0 ? '/' + suffix : '');
      const confirmation = kind === 'enable' ? '' : '?confirmSystem=' + (confirmSystem ? 'true' : 'false') + (kind === 'uninstall' ? '&removeData=' + (removeData ? 'true' : 'false') : '');
      try {
        const raw = await lifecycleRef.current({
          path: path + confirmation,
          method: kind === 'uninstall' ? 'DELETE' : 'POST'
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
      }
    },
    [notifyFailure, notifyReceipt, t]
  );

  return useMemo(() => ({ startLifecycle }), [startLifecycle]);
}
