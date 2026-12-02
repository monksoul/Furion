import type { OperationResult } from '@/lib/api/schemas';
import { ApiError } from '@/lib/errors';
import { receiptStageKey, type OperationReceipt } from '@/lib/tasks/receipt';
import { toTaskError } from '@/lib/tasks/task-feedback';
import { newTaskId, useTasks, type TaskKind, type TaskOptions, type TaskRecord, type TaskStatus } from '@/stores/tasks';

/** 新建任务时由调用方指定的字段 */
export interface NewTaskRecordInit {
  /** 任务类型 */
  kind: TaskKind;
  /** 目标插件标识；宿主任务为 null */
  targetId: string | null;
  /** 目标展示名 */
  targetLabel: string;
  /** 初始状态 */
  status: TaskStatus;
  /** 初始阶段文案键 */
  stage: string;
  /** 请求选项，默认空对象 */
  options?: TaskOptions;
  /** 上传的插件包，默认 null */
  file?: File | null;
  /** 操作前记录的版本，默认 null */
  versionBefore?: string | null;
}

/**
 * 构造一条待入队任务
 *
 * 未指定的字段使用默认值
 *
 * @param init 任务类型、目标与起始阶段
 * @returns 已填充默认值的任务记录
 */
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
    canCancel: false
  };
}

/**
 * 安装或升级失败后的阶段文案键
 *
 * @param kind 任务类型
 * @returns 阶段文案键
 */
export function failureStage(kind: TaskKind): string {
  if (kind === 'install') return 'stage.installFailed';
  if (kind === 'upgrade') return 'stage.upgradeFailed';
  return 'stage.failed';
}

/**
 * 回执结论对应的任务状态
 *
 * 待重启、待清理与清理受阻都不算 success
 */
export function statusOfReceipt(receipt: OperationReceipt): TaskStatus {
  switch (receipt.outcome) {
    case 'failed': return 'error';
    case 'accepted': return 'accepted';
    case 'pending-restart':
    case 'pending-cleanup': return 'pending';
    case 'cleanup-blocked': return 'blocked';
    default: return 'success';
  }
}

/**
 * 把失败写回任务
 *
 * @param taskId 任务标识
 * @param error 捕获到的错误
 * @param kind 任务类型
 */
export function applyFailure(taskId: string, error: unknown, kind: TaskKind): void {
  if (error instanceof ApiError && error.kind === 'aborted') {
    useTasks.getState().patch(taskId, {
      status: 'canceled',
      stage: 'stage.canceled',
      finishedAt: Date.now(),
      canCancel: false
    });
    return;
  }
  useTasks.getState().patch(taskId, {
    status: 'error',
    stage: failureStage(kind),
    finishedAt: Date.now(),
    canCancel: false,
    receipt: null,
    error: toTaskError(error)
  });
}

/**
 * 把操作回执写回任务
 *
 * 只有回读证据支持时才显示成功
 *
 * @param taskId 任务标识
 * @param receipt 回执
 * @param result 接口返回的操作结果
 */
export function applyReceipt(taskId: string, receipt: OperationReceipt, result: OperationResult): void {
  // 后端卸载回执恒为 uninstalling，展示为已受理、后台清理中
  const uninstallingAccepted = result.state === 'uninstalling' && receipt.outcome === 'accepted';
  useTasks.getState().patch(taskId, {
    status: statusOfReceipt(receipt),
    stage: uninstallingAccepted ? 'stage.uninstalling' : receiptStageKey(receipt.outcome),
    finishedAt: Date.now(),
    canCancel: false,
    receipt,
    resultPlugins: result.plugins,
    resultState: result.state,
    error: receipt.outcome === 'failed'
      ? {
          status: null,
          code: null,
          traceId: null,
          message: receipt.detail ?? '',
          messageKey: receipt.messageKey,
          nextStepKey: receipt.nextStepKey ?? undefined
        }
      : null
  });
}
