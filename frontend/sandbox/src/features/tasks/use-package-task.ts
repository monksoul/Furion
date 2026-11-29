'use client';

import { useCallback, useMemo, useRef } from 'react';
import { useTranslations } from 'next-intl';
import useSWRMutation from 'swr/mutation';
import { uploadPackage, type PackageUploadOptions } from '@/lib/api/upload';
import { refreshAttentionSurfaces, refreshPluginSurfaces } from '@/lib/api/hooks';
import { ApiError } from '@/lib/errors';
import { buildPackageReceipt } from '@/lib/tasks/receipt';
import { useTasks, type TaskOptions, type TaskRecord } from '@/stores/tasks';
import { openTaskTray } from '@/stores/ui';
import { registerTaskController, releaseTaskController } from './controllers';
import { parseOperation, readEvidence, unconfirmedReceipt } from './receipt-runner';
import { applyFailure, applyReceipt, buildTaskRecord, failureStage } from './task-updates';
import type { TaskNotifications } from './use-task-notifications';

/** 安装/升级任务动作。 */
export interface PackageTaskActions {
  /** 新建安装/升级任务并开始上传，返回任务标识。 */
  startPackage: (
    kind: 'install' | 'upgrade',
    file: File,
    options: TaskOptions,
    label: string,
    targetId: string | null,
    versionBefore?: string | null
  ) => string;
  /** 重新上传失败任务的文件。 */
  retryPackage: (taskId: string) => void;
  /** 批准作者后重试。 */
  retryTrust: (taskId: string) => void;
  /** 覆盖保留身份后重试。 */
  retryIdentity: (taskId: string) => void;
}

/**
 * 安装与升级任务：上传、回读回执、信任与身份冲突分支。
 *
 * 上传任务持有 AbortController，取消只中止上传；信任与身份冲突转成需要确认的任务状态。
 *
 * @param notifications 共享的失败与回执提示
 * @returns 引用稳定的安装/升级动作
 */
export function usePackageTask(notifications: TaskNotifications): PackageTaskActions {
  const t = useTranslations('task');
  const { notifyFailure, notifyReceipt } = notifications;

  const packageTrigger = useSWRMutation(
    '/plugins/package',
    async (_key, { arg }: { arg: { file: File; kind: 'install' | 'upgrade'; options: PackageUploadOptions; signal: AbortSignal } }) =>
      uploadPackage(arg.file, arg.kind, arg.options, arg.signal)
  );
  const triggerRef = useRef(packageTrigger.trigger);
  triggerRef.current = packageTrigger.trigger;

  /** 上传并处理安装/升级任务；信任与身份冲突转成需要确认的状态。 */
  const executePackage = useCallback(async (task: TaskRecord, overrides: TaskOptions): Promise<void> => {
    if (task.file === null) {
      useTasks.getState().patch(task.id, {
        status: 'error',
        stage: failureStage(task.kind),
        finishedAt: Date.now(),
        canCancel: false,
        error: {
          status: null,
          code: 'console.file_unavailable',
          traceId: null,
          message: 'The selected package is no longer available after a page reload.',
          messageKey: 'task.fileUnavailable',
          nextStepKey: 'task.fileUnavailableNext'
        }
      });
      return;
    }

    const controller = registerTaskController(task.id);
    const options: PackageUploadOptions = { ...task.options, ...overrides };
    useTasks.getState().patch(task.id, {
      status: 'running',
      stage: 'stage.uploading',
      canCancel: true,
      error: null,
      receipt: null,
      trust: null,
      identity: null,
      options,
      finishedAt: null
    });

    try {
      const raw = await triggerRef.current({
        file: task.file,
        kind: task.kind === 'upgrade' ? 'upgrade' : 'install',
        options,
        signal: controller.signal
      });
      const result = parseOperation(raw);
      useTasks.getState().patch(task.id, { stage: 'stage.verifying' });
      const installedId = result.plugins.length > 0 ? result.plugins[result.plugins.length - 1] ?? null : null;
      const targetId = task.kind === 'upgrade' ? task.targetId : installedId;
      const evidence = await readEvidence(targetId, task.versionBefore);
      const receipt = evidence === null
        ? unconfirmedReceipt()
        : task.kind === 'upgrade'
          ? buildPackageReceipt('upgrade', evidence)
          : buildPackageReceipt('install', evidence);
      if (task.kind === 'upgrade') refreshAttentionSurfaces();
      refreshPluginSurfaces();
      applyReceipt(task.id, receipt, result);
      notifyReceipt(receipt, task.id);
    } catch (error) {
      if (error instanceof ApiError && error.kind === 'trust') {
        useTasks.getState().patch(task.id, {
          status: 'needs-trust',
          stage: 'stage.trustRequired',
          canCancel: false,
          trust: error.trust,
          options
        });
        // 信任冲突由任务托盘给出批准入口。
        openTaskTray();
        return;
      }
      if (error instanceof ApiError && error.kind === 'identity') {
        useTasks.getState().patch(task.id, {
          status: 'needs-identity',
          stage: 'stage.identityRequired',
          canCancel: false,
          identity: error.identity,
          options
        });
        openTaskTray();
        return;
      }
      applyFailure(task.id, error, task.kind);
      notifyFailure(t(task.kind === 'upgrade' ? 'kindUpgrade' : 'kindInstall'), error, task.id);
      refreshPluginSurfaces();
    } finally {
      releaseTaskController(task.id);
    }
  }, [notifyFailure, notifyReceipt, t]);

  /** 新建安装/升级任务并开始上传。 */
  const startPackage = useCallback(
    (kind: 'install' | 'upgrade', file: File, options: TaskOptions, label: string, targetId: string | null, versionBefore: string | null = null) => {
      const task = buildTaskRecord({
        kind,
        targetId,
        targetLabel: label,
        status: 'queued',
        stage: 'stage.queued',
        options,
        file,
        versionBefore
      });
      useTasks.getState().add(task);
      void executePackage(task, {});
      return task.id;
    },
    [executePackage]
  );

  /**
   * 重新上传失败任务的文件。
   *
   * @param taskId 任务标识
   */
  const retryPackage = useCallback(
    (taskId: string) => {
      const task = useTasks.getState().tasks.find((candidate) => candidate.id === taskId);
      if (!task || task.file === null) return;
      void executePackage(task, {});
    },
    [executePackage]
  );

  /**
   * 批准作者后重试。
   *
   * @param taskId 任务标识
   */
  const retryTrust = useCallback(
    (taskId: string) => {
      const task = useTasks.getState().tasks.find((candidate) => candidate.id === taskId);
      if (!task || task.file === null) return;
      void executePackage(task, { approve: true });
    },
    [executePackage]
  );

  /**
   * 覆盖保留身份后重试。
   *
   * @param taskId 任务标识
   */
  const retryIdentity = useCallback(
    (taskId: string) => {
      const task = useTasks.getState().tasks.find((candidate) => candidate.id === taskId);
      if (!task || task.file === null || task.options.overrideReservedIdentity === true) return;
      void executePackage(task, { overrideReservedIdentity: true });
    },
    [executePackage]
  );

  return useMemo(
    () => ({ startPackage, retryPackage, retryTrust, retryIdentity }),
    [startPackage, retryPackage, retryTrust, retryIdentity]
  );
}
