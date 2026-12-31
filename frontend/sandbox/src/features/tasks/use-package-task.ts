'use client';

import { useCallback, useMemo, useRef } from 'react';
import { useTranslations } from 'next-intl';
import useSWRMutation from 'swr/mutation';
import { uploadPackage, type PackageUploadOptions } from '@/lib/api/upload';
import { runFeedPackage } from '@/lib/api/feed-package';
import { refreshAttentionSurfaces, refreshPluginSurfaces } from '@/lib/api/hooks';
import { ApiError } from '@/lib/errors';
import { buildPackageReceipt } from '@/lib/tasks/receipt';
import { usePreferences } from '@/stores/preferences';
import { useSession } from '@/stores/session';
import { useTasks, isActiveStatus, type TaskFeedTarget, type TaskOptions, type TaskRecord } from '@/stores/tasks';
import { openTaskTray } from '@/stores/ui';
import { registerTaskController, releaseTaskController } from './controllers';
import { parseOperation, readEvidence, unconfirmedReceipt } from './receipt-runner';
import { startTaskFollowUp } from './task-follow-up';
import { applyFailure, applyReceipt, buildTaskRecord, failureStage } from './task-updates';
import type { TaskNotifications } from './use-task-notifications';

/** 安装/升级任务动作 */
export interface PackageTaskActions {
  /** 新建安装/升级任务并开始上传 */
  startPackage: (
    kind: 'install' | 'upgrade',
    file: File,
    options: TaskOptions,
    label: string,
    targetId: string | null,
    versionBefore?: string | null,
  ) => string;
  /** 新建从插件包源安装/升级的任务 */
  startFeedPackage: (
    kind: 'install' | 'upgrade',
    target: {
      sourceId: string;
      pluginId: string;
      version: string;
      label: string;
      versionBefore: string | null;
    },
    options: TaskOptions,
  ) => string;
  /** 重新上传失败任务的文件 */
  retryPackage: (taskId: string) => void;
  /** 批准作者后重试 */
  retryTrust: (taskId: string) => void;
  /** 覆盖保留身份后重试 */
  retryIdentity: (taskId: string) => void;
}

/** 读取插件源当前安装选项，缺少受信权限时关闭特权项 */
function currentFeedOptions(): TaskOptions {
  const account = useSession.getState().account;
  const canTrust = account?.capabilities.pluginsTrust === true || account?.capabilities.pluginsManage === true;
  const preferences = usePreferences.getState();
  return {
    allowUnsigned: canTrust && preferences.feedAllowUnsigned,
    confirmSystem: canTrust && preferences.feedConfirmSystem,
  };
}

/** 插件源任务重试时应用最新安装选项，上传任务沿用创建时的选项 */
function retryOverrides(task: TaskRecord, overrides: TaskOptions): TaskOptions {
  return task.feed != null ? { ...currentFeedOptions(), ...overrides } : overrides;
}

/** 安装与升级任务 */
export function usePackageTask(notifications: TaskNotifications): PackageTaskActions {
  const t = useTranslations('task');
  const { notifyFailure, notifyReceipt } = notifications;

  const packageTrigger = useSWRMutation(
    '/plugins/package',
    async (
      _key,
      { arg }: { arg: { file: File; kind: 'install' | 'upgrade'; options: PackageUploadOptions; signal: AbortSignal } },
    ) => uploadPackage(arg.file, arg.kind, arg.options, arg.signal),
  );
  const triggerRef = useRef(packageTrigger.trigger);
  triggerRef.current = packageTrigger.trigger;

  const executePackage = useCallback(
    async (task: TaskRecord, overrides: TaskOptions): Promise<void> => {
      if (task.file === null && task.feed == null) {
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
            nextStepKey: 'task.fileUnavailableNext',
          },
        });
        return;
      }

      const controller = registerTaskController(task.id);
      const options: PackageUploadOptions = { ...task.options, ...overrides };
      useTasks.getState().patch(task.id, {
        status: 'running',
        stage: task.feed != null ? 'stage.downloading' : 'stage.uploading',
        canCancel: true,
        error: null,
        receipt: null,
        trust: null,
        identity: null,
        options,
        finishedAt: null,
      });

      try {
        const raw =
          task.feed != null
            ? await runFeedPackage(
                task.feed,
                task.kind === 'upgrade' ? 'upgrade' : 'install',
                options,
                controller.signal,
              )
            : await triggerRef.current({
                file: task.file as File,
                kind: task.kind === 'upgrade' ? 'upgrade' : 'install',
                options,
                signal: controller.signal,
              });
        const result = parseOperation(raw);
        useTasks.getState().patch(task.id, { stage: 'stage.verifying' });
        const installedId = result.plugins.length > 0 ? (result.plugins[result.plugins.length - 1] ?? null) : null;
        const targetId = task.kind === 'upgrade' ? (task.targetId ?? installedId) : (installedId ?? task.targetId);
        const evidence = await readEvidence(targetId, task.versionBefore);
        const receipt =
          evidence === null
            ? unconfirmedReceipt()
            : task.kind === 'upgrade'
              ? buildPackageReceipt('upgrade', evidence)
              : buildPackageReceipt('install', evidence);
        refreshPluginSurfaces();
        refreshAttentionSurfaces();
        applyReceipt(task.id, receipt, result);
        startTaskFollowUp(task.id, receipt);
        notifyReceipt(receipt, task.id);
      } catch (error) {
        if (error instanceof ApiError && error.kind === 'trust') {
          useTasks.getState().patch(task.id, {
            status: 'needs-trust',
            stage: 'stage.trustRequired',
            canCancel: false,
            trust: error.trust,
            options,
          });
          openTaskTray();
          return;
        }
        if (error instanceof ApiError && error.kind === 'identity') {
          useTasks.getState().patch(task.id, {
            status: 'needs-identity',
            stage: 'stage.identityRequired',
            canCancel: false,
            identity: error.identity,
            options,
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
    },
    [notifyFailure, notifyReceipt, t],
  );

  const startPackage = useCallback(
    (
      kind: 'install' | 'upgrade',
      file: File,
      options: TaskOptions,
      label: string,
      targetId: string | null,
      versionBefore: string | null = null,
    ) => {
      const task = buildTaskRecord({
        kind,
        targetId,
        targetLabel: label,
        status: 'queued',
        stage: 'stage.queued',
        options,
        file,
        versionBefore,
      });
      useTasks.getState().add(task);
      void executePackage(task, {});
      return task.id;
    },
    [executePackage],
  );

  const startFeedPackage = useCallback(
    (
      kind: 'install' | 'upgrade',
      target: {
        sourceId: string;
        pluginId: string;
        version: string;
        label: string;
        versionBefore: string | null;
      },
      options: TaskOptions,
    ) => {
      const feed: TaskFeedTarget = {
        sourceId: target.sourceId,
        pluginId: target.pluginId,
        version: target.version,
      };
      const task = buildTaskRecord({
        kind,
        targetId: target.pluginId,
        targetLabel: target.label,
        status: 'queued',
        stage: 'stage.queued',
        options,
        feed,
        versionBefore: target.versionBefore,
      });
      useTasks.getState().add(task);
      void executePackage(task, {});
      return task.id;
    },
    [executePackage],
  );

  const retryPackage = useCallback(
    (taskId: string) => {
      const task = useTasks.getState().tasks.find((candidate) => candidate.id === taskId);
      if (!task || isActiveStatus(task.status) || (task.file === null && task.feed == null)) return;
      void executePackage(task, retryOverrides(task, {}));
    },
    [executePackage],
  );

  const retryTrust = useCallback(
    (taskId: string) => {
      const task = useTasks.getState().tasks.find((candidate) => candidate.id === taskId);
      if (!task || task.status !== 'needs-trust' || (task.file === null && task.feed == null)) return;
      void executePackage(task, retryOverrides(task, { approve: true }));
    },
    [executePackage],
  );

  const retryIdentity = useCallback(
    (taskId: string) => {
      const task = useTasks.getState().tasks.find((candidate) => candidate.id === taskId);
      if (
        !task ||
        task.status !== 'needs-identity' ||
        (task.file === null && task.feed == null) ||
        task.options.overrideReservedIdentity === true
      ) {
        return;
      }
      void executePackage(task, retryOverrides(task, { overrideReservedIdentity: true }));
    },
    [executePackage],
  );

  return useMemo(
    () => ({ startPackage, startFeedPackage, retryPackage, retryTrust, retryIdentity }),
    [startPackage, startFeedPackage, retryPackage, retryTrust, retryIdentity],
  );
}
