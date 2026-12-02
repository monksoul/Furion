'use client';

import { useCallback, useMemo } from 'react';
import { useTranslations } from 'next-intl';
import { useToast } from '@astryxdesign/core/Toast';
import { apiRequest } from '@/lib/api/client';
import { refreshHealthSurfaces, refreshPluginSurfaces } from '@/lib/api/hooks';
import { RestartResultSchema } from '@/lib/api/schemas';
import { ApiError } from '@/lib/errors';
import { useSession } from '@/stores/session';
import { useTasks } from '@/stores/tasks';
import { registerTaskController, releaseTaskController } from './controllers';
import { probeRestartHealth } from './restart-polling';
import { applyFailure, buildTaskRecord } from './task-updates';
import type { TaskNotifications } from './use-task-notifications';
import { reconcileOpenTasks } from './task-reconciliation';

/** 受管重启动作 */
export interface HostRestartActions {
  /** 执行受管重启，并在页面可见时轮询健康状态直到宿主恢复 */
  startRestart: () => Promise<void>;
}

/**
 * 受管重启任务：提交重启请求并轮询宿主健康
 *
 * 202 为新实例已拉起；健康恢复只能证明已重新连接，无法确认实例身份
 *
 * @param notifications 共享的失败提示
 * @returns 引用稳定的重启动作
 */
export function useHostRestart(notifications: TaskNotifications): HostRestartActions {
  const t = useTranslations('task');
  const toast = useToast();
  const { notifyFailure } = notifications;
  const canHealth = useSession((state) => state.account?.capabilities.healthView === true);

  /** 执行受管重启，并在页面可见时轮询健康状态直到宿主恢复 */
  const startRestart = useCallback(async () => {
    const task = buildTaskRecord({
      kind: 'restart',
      targetId: null,
      targetLabel: 'host',
      status: 'running',
      stage: 'stage.restarting'
    });
    useTasks.getState().add(task);
    const controller = registerTaskController(task.id);

    try {
      let failureReason: string | null = null;
      // 202 为新实例已拉起；超时或网络中断不判定成功或失败
      let launchConfirmed = false;
      try {
        const raw = await apiRequest<unknown>('host/restart', { method: 'POST', signal: controller.signal, timeoutMs: 30_000 });
        const parsed = RestartResultSchema.safeParse(raw);
        if (parsed.success) {
          if (parsed.data.restarted) launchConfirmed = true;
          else failureReason = parsed.data.failureReason;
        }
      } catch (error) {
        if (error instanceof ApiError && error.status === 503) {
          failureReason = error.message;
        } else if (!(error instanceof ApiError && error.status === 0)) {
          throw error;
        }
      }

      if (failureReason !== null) {
        useTasks.getState().patch(task.id, {
          status: 'error',
          stage: 'stage.restartFailed',
          finishedAt: Date.now(),
          error: {
            status: 503,
            code: 'console.restart_failed',
            traceId: null,
            message: failureReason,
            messageKey: 'errors.restartFailed.message',
            nextStepKey: 'errors.restartFailed.next'
          }
        });
        refreshHealthSurfaces();
        notifyFailure(t('kindRestart'), new ApiError({ status: 503, code: 'console.restart_failed', message: failureReason }), task.id);
        return;
      }

      useTasks.getState().patch(task.id, { status: 'waiting', stage: 'stage.waitingForHost' });
      if (!canHealth) {
        // 恢复轮询依赖 health.view；缺少权限时只能给出已受理结论
        useTasks.getState().patch(task.id, {
          status: 'accepted',
          stage: 'stage.accepted',
          finishedAt: Date.now(),
          resultPlugins: [],
          error: {
            status: null,
            code: 'console.restart_unverified_no_health',
            traceId: null,
            message: 'This account lacks health.view, so host recovery cannot be verified.',
            messageKey: launchConfirmed ? 'task.restartLaunchNoHealth' : 'task.restartNoHealth',
            nextStepKey: 'task.restartNoHealthNext'
          }
        });
        refreshHealthSurfaces();
        refreshPluginSurfaces();
        return;
      }
      const { lastStatus, sawOutage, authLost } = await probeRestartHealth(controller.signal);
      const unconfirmed = lastStatus !== null && !launchConfirmed && !sawOutage;
      if (lastStatus === null) {
        if (authLost) {
          useTasks.getState().patch(task.id, {
            status: 'accepted',
            stage: 'stage.accepted',
            finishedAt: Date.now(),
            error: {
              status: null,
              code: 'console.restart_unverified',
              traceId: null,
              message: 'The session expired before the restart result could be verified.',
              messageKey: 'task.restartAuthLost',
              nextStepKey: 'task.restartAuthLostNext'
            }
          });
        } else {
          useTasks.getState().patch(task.id, {
            status: 'error',
            stage: 'stage.restartTimeout',
            finishedAt: Date.now(),
            error: {
              status: null,
              code: 'console.restart_timeout',
              traceId: null,
              message: 'The host did not answer health checks within 60 seconds.',
              messageKey: 'task.restartTimeout',
              nextStepKey: 'task.restartTimeoutNext'
            }
          });
          notifyFailure(t('kindRestart'), new ApiError({ status: 0, code: 'console.restart_timeout', message: 'timeout' }), task.id);
        }
      } else if (unconfirmed) {
        useTasks.getState().patch(task.id, {
          status: 'accepted',
          stage: 'stage.accepted',
          finishedAt: Date.now(),
          resultState: lastStatus,
          resultPlugins: [],
          error: {
            status: null,
            code: 'console.restart_unconfirmed',
            traceId: null,
            message: 'The restart request was accepted, but no restart signal was observed.',
            messageKey: 'task.restartUnconfirmed',
            nextStepKey: 'task.restartUnconfirmedNext'
          }
        });
      } else {
        useTasks.getState().patch(task.id, {
          status: 'success',
          stage: 'stage.restarted',
          finishedAt: Date.now(),
          resultState: lastStatus,
          resultPlugins: []
        });
        toast({ type: 'info', uniqueID: 'task-success-' + task.id, body: t('toast.restart') });
      }
      refreshHealthSurfaces();
      refreshPluginSurfaces();
      if (lastStatus !== null) void reconcileOpenTasks();
    } catch (error) {
      applyFailure(task.id, error, 'restart');
      notifyFailure(t('kindRestart'), error, task.id);
    } finally {
      releaseTaskController(task.id);
    }
  }, [canHealth, notifyFailure, t, toast]);

  return useMemo(() => ({ startRestart }), [startRestart]);
}
