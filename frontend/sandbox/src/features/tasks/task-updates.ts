import type { OperationResult } from '@/lib/api/schemas';
import { ApiError } from '@/lib/errors';
import { receiptStageKey, type OperationReceipt } from '@/lib/tasks/receipt';
import { toTaskError } from '@/lib/tasks/task-feedback';
import {
  newTaskId,
  useTasks,
  type TaskFeedTarget,
  type TaskKind,
  type TaskOptions,
  type TaskRecord,
  type TaskStatus,
} from '@/stores/tasks';

/** 新建任务时由调用方指定的字段 */
export interface NewTaskRecordInit {
  /** 任务类型 */
  kind: TaskKind;
  /** 目标插件标识 */
  targetId: string | null;
  /** 目标展示名 */
  targetLabel: string;
  /** 初始状态 */
  status: TaskStatus;
  /** 初始阶段文案键 */
  stage: string;
  /** 请求选项 */
  options?: TaskOptions;
  /** 上传的插件包 */
  file?: File | null;
  /** 源里的插件包目标 */
  feed?: TaskFeedTarget | null;
  /** 操作前记录的版本 */
  versionBefore?: string | null;
}

/** 构造一条待入队任务 */
export function buildTaskRecord(init: NewTaskRecordInit): TaskRecord {
  return {
    id: newTaskId(),
    kind: init.kind,
    targetId: init.targetId,
    targetLabel: init.targetLabel,
    status: init.status,
    stage: init.stage,
    startedAt: Date.now(),
    finishedAt: null,
    error: null,
    receipt: null,
    versionBefore: init.versionBefore ?? null,
    trust: null,
    identity: null,
    resultPlugins: [],
    resultState: null,
    options: init.options ?? {},
    file: init.file ?? null,
    feed: init.feed ?? null,
    canCancel: false,
  };
}

/** 安装或升级失败后的阶段文案键 */
export function failureStage(kind: TaskKind): string {
  if (kind === 'install') return 'stage.installFailed';
  if (kind === 'upgrade') return 'stage.upgradeFailed';
  return 'stage.failed';
}

/** 回执结论对应的任务状态 */
export function statusOfReceipt(receipt: OperationReceipt): TaskStatus {
  switch (receipt.outcome) {
    case 'failed':
      return 'error';
    case 'accepted':
      return 'accepted';
    case 'pending-restart':
    case 'pending-cleanup':
      return 'pending';
    case 'cleanup-blocked':
      return 'blocked';
    default:
      return 'success';
  }
}

/** 把失败写回任务 */
export function applyFailure(taskId: string, error: unknown, kind: TaskKind): void {
  if (error instanceof ApiError && error.kind === 'aborted') {
    useTasks.getState().patch(taskId, {
      status: 'canceled',
      stage: 'stage.canceled',
      finishedAt: Date.now(),
      canCancel: false,
    });
    return;
  }
  useTasks.getState().patch(taskId, {
    status: 'error',
    stage: failureStage(kind),
    finishedAt: Date.now(),
    canCancel: false,
    receipt: null,
    error: toTaskError(error),
  });
}

/** 把操作回执写回任务 */
export function applyReceipt(taskId: string, receipt: OperationReceipt, result: OperationResult): void {
  const uninstallingAccepted = result.state === 'uninstalling' && receipt.outcome === 'accepted';
  useTasks.getState().patch(taskId, {
    status: statusOfReceipt(receipt),
    stage: uninstallingAccepted ? 'stage.uninstalling' : receiptStageKey(receipt.outcome),
    finishedAt: Date.now(),
    canCancel: false,
    receipt,
    resultPlugins: result.plugins,
    resultState: result.state,
    error:
      receipt.outcome === 'failed'
        ? {
            status: null,
            code: null,
            traceId: null,
            message: receipt.detail ?? '',
            messageKey: receipt.messageKey,
            nextStepKey: receipt.nextStepKey ?? undefined,
          }
        : null,
  });
}
