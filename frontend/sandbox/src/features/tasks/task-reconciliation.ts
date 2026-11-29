import { buildLifecycleReceipt, buildPackageReceipt, receiptStageKey, type OperationReceipt } from '@/lib/tasks/receipt';
import type { TaskRecord } from '@/stores/tasks';
import { useTasks } from '@/stores/tasks';
import { readEvidence } from './receipt-runner';
import { statusOfReceipt } from './task-updates';

/** 一次重新判定的结果。 */
export interface ReconcileResult {
  /** 参与判定的任务数。 */
  checked: number;
  /** 结论有变化的任务数。 */
  updated: number;
  /** 由待处理转为完成的任务数。 */
  completed: number;
}

/** 同一时刻只跑一轮；重启完成与启动恢复同时触发时复用同一次回读。 */
let inFlight: Promise<ReconcileResult> | null = null;

/**
 * 重新判定仍未收尾的插件任务
 *
 * 待重启/待清理/待确认的任务只记录创建时的回读结论；宿主重启或页面重新加载后，
 * 以后端最新台账重新判定：台账已清的转为完成，仍在的更新原因，读不到的保持待确认。
 * 重启任务自身不做回读，由重启流程更新。
 *
 * @returns 判定统计；已有判定在飞时复用同一次结果
 */
export function reconcileOpenTasks(): Promise<ReconcileResult> {
  if (inFlight !== null) return inFlight;
  inFlight = runReconcile().finally(() => {
    inFlight = null;
  });
  return inFlight;
}

/** 任务是否需要用最新台账复核：只处理插件类且仍待关注的终态。 */
function isCandidate(task: TaskRecord): boolean {
  if (task.kind === 'restart') return false;
  if (task.targetId === null) return false;
  return task.status === 'pending' || task.status === 'blocked' || task.status === 'accepted';
}

/** 回执是否与任务上已有的结论不同。 */
function isReceiptChanged(previous: OperationReceipt | null, next: OperationReceipt): boolean {
  if (previous === null) return true;
  return previous.outcome !== next.outcome
    || previous.messageKey !== next.messageKey
    || previous.caveatKey !== next.caveatKey
    || previous.reason !== next.reason
    || previous.targetVersion !== next.targetVersion;
}

/** 按任务类型重新读取证据并生成回执。 */
async function rebuildReceipt(task: TaskRecord): Promise<OperationReceipt | null> {
  if (task.kind === 'restart') return null;
  // 回执只需要列表行状态与台账；不读详情，插件已卸载时也不会产生无意义的 404。
  const evidence = await readEvidence(task.targetId, task.versionBefore, false);
  if (evidence === null) return null;
  if (task.kind === 'install' || task.kind === 'upgrade') return buildPackageReceipt(task.kind, evidence);
  return buildLifecycleReceipt(task.kind, evidence);
}

/** 执行一轮复核。 */
async function runReconcile(): Promise<ReconcileResult> {
  const candidates = useTasks.getState().tasks.filter(isCandidate);
  let updated = 0;
  let completed = 0;
  for (const task of candidates) {
    const receipt = await rebuildReceipt(task);
    if (receipt === null) continue;
    const status = statusOfReceipt(receipt);
    if (status === task.status && !isReceiptChanged(task.receipt, receipt)) continue;
    updated += 1;
    if (status === 'success') completed += 1;
    useTasks.getState().patch(task.id, {
      status,
      stage: receiptStageKey(receipt.outcome),
      receipt,
      finishedAt: status === 'success' ? Date.now() : task.finishedAt,
      canCancel: false,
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
  return { checked: candidates.length, updated, completed };
}
