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
import { probeRestartHealth, readCurrentHostInstance, type HostInstance } from './restart-polling';
import {
  acceptedRestartNotice,
  readHandover,
  readHandoverFromError,
  readRestartCode,
  readRestartCodeFromError,
  restartAuthLostNotice,
  restartNoHealthMessageKey,
  restartTimeoutNotice,
  type RestartCode,
  type RestartHandover,
} from './restart-handover';
import { applyFailure, buildTaskRecord } from './task-updates';
import type { TaskNotifications } from './use-task-notifications';
import { reconcileOpenTasks } from './task-reconciliation';

/** 受管重启动作 */
export interface HostRestartActions {
  /** 执行受管重启 */
  startRestart: () => Promise<void>;
}

/** 受管重启任务 */
export function useHostRestart(notifications: TaskNotifications): HostRestartActions {
  const t = useTranslations('task');
  const toast = useToast();
  const { notifyFailure } = notifications;
  const canHealth = useSession((state) => state.account?.capabilities.healthView === true);

  const startRestart = useCallback(async () => {
    const task = buildTaskRecord({
      kind: 'restart',
      targetId: null,
      targetLabel: 'host',
      status: 'running',
      stage: 'stage.restarting',
    });
    useTasks.getState().add(task);
    const controller = registerTaskController(task.id);

    try {
      let before: HostInstance | null = null;
      if (canHealth) {
        try {
          before = await readCurrentHostInstance(controller.signal);
        } catch (error) {
          if (error instanceof ApiError && error.kind === 'aborted') throw error;
        }
      }

      let accepted = false;
      let handover: RestartHandover = 'unknown';
      let code: RestartCode | null = null;
      let failureReason: string | null = null;
      let retryable = false;
      try {
        const raw = await apiRequest<unknown>('host/restart', {
          method: 'POST',
          signal: controller.signal,
          timeoutMs: 30_000,
        });
        const parsed = RestartResultSchema.safeParse(raw);
        if (parsed.success) {
          handover = readHandover(parsed.data);
          code = readRestartCode(parsed.data);
          if (code === 'host.restart_failed') {
            failureReason = parsed.data.failureReason ?? 'The host restart failed.';
            retryable = true;
          } else if (code === 'host.restart_handover_committed') {
            accepted = true;
            handover = 'committed';
          } else if (code === 'host.restart_in_progress') {
            accepted = true;
          } else if (parsed.data.restarted) {
            accepted = true;
          } else if (parsed.data.failureReason !== null && parsed.data.failureReason !== undefined) {
            failureReason = parsed.data.failureReason;
            retryable = handover !== 'committed';
          } else {
            accepted = true;
          }
        }
      } catch (error) {
        if (error instanceof ApiError && error.status === 503) {
          handover = readHandoverFromError(error);
          code = readRestartCodeFromError(error);
          if (code === 'host.restart_failed') {
            failureReason = error.message;
            retryable = true;
          } else if (code === 'host.restart_handover_committed') {
            accepted = true;
            handover = 'committed';
          } else if (code === 'host.restart_in_progress') {
            accepted = true;
          } else {
            failureReason = error.message;
            retryable = handover === 'not-committed';
            accepted = !retryable;
          }
        } else if (!(error instanceof ApiError && error.status === 0)) {
          throw error;
        }
      }

      if (failureReason !== null && retryable) {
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
            nextStepKey: 'errors.restartFailed.next',
          },
        });
        refreshHealthSurfaces();
        notifyFailure(
          t('kindRestart'),
          new ApiError({ status: 503, code: 'console.restart_failed', message: failureReason }),
          task.id,
        );
        return;
      }

      useTasks.getState().patch(task.id, {
        status: 'waiting',
        stage: 'stage.waitingForHost',
        instanceIdBefore: before?.instanceId ?? null,
        error: acceptedRestartNotice(handover, code),
      });
      if (!canHealth) {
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
            messageKey: restartNoHealthMessageKey(handover),
            nextStepKey: 'task.restartNoHealthNext',
          },
        });
        refreshHealthSurfaces();
        refreshPluginSurfaces();
        return;
      }
      const probe = await probeRestartHealth(controller.signal);
      const { lastStatus, sawOutage, authLost } = probe;
      const instanceChanged =
        before?.instanceId != null && probe.instanceId !== null && before.instanceId !== probe.instanceId;
      const restarted = sawOutage || instanceChanged;
      const instancePatch = {
        instanceIdAfter: probe.instanceId,
        hostStartedAtUtc: probe.startedAtUtc,
      };
      if (lastStatus === null) {
        if (authLost) {
          useTasks.getState().patch(task.id, {
            status: 'accepted',
            stage: 'stage.accepted',
            finishedAt: Date.now(),
            ...instancePatch,
            error: restartAuthLostNotice(handover),
          });
        } else {
          const notice = restartTimeoutNotice(handover);
          useTasks.getState().patch(task.id, {
            status: 'error',
            stage: 'stage.restartTimeout',
            finishedAt: Date.now(),
            ...instancePatch,
            error: notice,
          });
          notifyFailure(
            t('kindRestart'),
            new ApiError({ status: 0, code: notice.code ?? 'console.restart_timeout', message: notice.message }),
            task.id,
          );
        }
      } else if (!accepted || !restarted) {
        useTasks.getState().patch(task.id, {
          status: 'accepted',
          stage: 'stage.accepted',
          finishedAt: Date.now(),
          resultState: lastStatus,
          resultPlugins: [],
          ...instancePatch,
          error: acceptedRestartNotice(handover, code),
        });
      } else {
        useTasks.getState().patch(task.id, {
          status: 'success',
          stage: 'stage.restarted',
          finishedAt: Date.now(),
          resultState: lastStatus,
          resultPlugins: [],
          ...instancePatch,
          error: null,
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
