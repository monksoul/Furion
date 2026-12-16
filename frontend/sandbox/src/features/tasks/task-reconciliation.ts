import {
  buildLifecycleReceipt,
  buildPackageReceipt,
  receiptStageKey,
  type OperationEvidence,
  type OperationReceipt,
} from '@/lib/tasks/receipt';
import type { TaskRecord } from '@/stores/tasks';
import { useTasks } from '@/stores/tasks';
import { readEvidence } from './receipt-runner';
import { statusOfReceipt } from './task-updates';

/** 一次重新判定的结果 */
export interface ReconcileResult {
  /** 参与判定的任务数 */
  checked: number;
  /** 结论有变化的任务数 */
  updated: number;
  /** 由待处理转为完成的任务数 */
  completed: number;
}

/** 同一时刻只跑一轮 */
let inFlight: Promise<ReconcileResult> | null = null;

/** 重新判定仍未收尾的插件任务 */
export function reconcileOpenTasks(): Promise<ReconcileResult> {
  if (inFlight !== null) return inFlight;
  inFlight = runReconcile().finally(() => {
    inFlight = null;
  });
  return inFlight;
}

/** 任务是否需要复核 */
function isCandidate(task: TaskRecord): boolean {
  if (task.kind === 'restart') return false;
  if (task.targetId === null) return false;
  if (task.followUpUntil !== undefined && task.followUpUntil !== null) return true;
  return (
    task.status === 'pending' ||
    task.status === 'blocked' ||
    task.status === 'accepted' ||
    task.status === 'interrupted'
  );
}

/** 任务是否仍处于可复核状态 */
function isOpenStatus(status: TaskRecord['status']): boolean {
  return status === 'pending' || status === 'blocked' || status === 'accepted' || status === 'interrupted';
}

/** 回执是否与任务上已有的结论不同 */
function isReceiptChanged(previous: OperationReceipt | null, next: OperationReceipt): boolean {
  if (previous === null) return true;
  return (
    previous.outcome !== next.outcome ||
    previous.messageKey !== next.messageKey ||
    previous.caveatKey !== next.caveatKey ||
    previous.reason !== next.reason ||
    previous.targetVersion !== next.targetVersion
  );
}

/** 判断已完成的任务是否被后续状态误降级为待确认 */
function isAcceptedDowngrade(task: TaskRecord, receipt: OperationReceipt): boolean {
  return task.receipt?.outcome === 'completed' && receipt.outcome === 'accepted';
}

/** 回读证据与回执 */
interface RebuiltReceipt {
  /** 回执 */
  receipt: OperationReceipt | null;
  /** 回读证据 */
  evidence: OperationEvidence | null;
}

/** 按任务类型重新读取证据并生成回执 */
async function rebuildReceipt(task: TaskRecord): Promise<RebuiltReceipt> {
  if (task.kind === 'restart') return { receipt: null, evidence: null };
  const evidence = await readEvidence(task.targetId, task.versionBefore, false);
  if (evidence === null) return { receipt: null, evidence: null };
  const receipt =
    task.kind === 'install' || task.kind === 'upgrade'
      ? buildPackageReceipt(task.kind, evidence)
      : buildLifecycleReceipt(task.kind, evidence);
  return { receipt, evidence };
}

/** 判断回执是否已到最终状态 */
function isFinalReceipt(receipt: OperationReceipt): boolean {
  return receipt.outcome === 'failed' || receipt.outcome === 'pending-restart' || receipt.outcome === 'cleanup-blocked';
}

/** 判断卸载是否已有明确的残留报告 */
function isUninstallSettled(receipt: OperationReceipt, evidence: OperationEvidence | null, pluginId: string): boolean {
  if (receipt.outcome !== 'completed' || evidence === null) return false;
  return evidence.residues.some(
    (entry) => entry.pluginId === pluginId && (entry.status === 'clean' || entry.status === 'no-load-context'),
  );
}

/** 执行一轮复核 */
async function runReconcile(): Promise<ReconcileResult> {
  const candidates = useTasks.getState().tasks.filter(isCandidate);
  let updated = 0;
  let completed = 0;
  let checked = 0;
  for (const task of candidates) {
    const deadline = task.followUpUntil ?? null;
    if (deadline !== null && deadline <= Date.now()) {
      useTasks.getState().patch(task.id, { followUpUntil: null });
      if (!isOpenStatus(task.status)) continue;
    }
    checked += 1;
    const rebuilt = await rebuildReceipt(task);
    const receipt = rebuilt.receipt;
    if (receipt === null) continue;
    const status = statusOfReceipt(receipt);
    if (!isAcceptedDowngrade(task, receipt) && (status !== task.status || isReceiptChanged(task.receipt, receipt))) {
      updated += 1;
      if (status === 'success') completed += 1;
      useTasks.getState().patch(task.id, {
        status,
        stage: receiptStageKey(receipt.outcome),
        receipt,
        finishedAt: status === 'success' ? Date.now() : task.finishedAt,
        canCancel: false,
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
    if (deadline !== null) {
      const settled =
        isFinalReceipt(receipt) ||
        (task.kind === 'uninstall' && isUninstallSettled(receipt, rebuilt.evidence, task.targetId ?? ''));
      if (settled || Date.now() >= deadline) {
        useTasks.getState().patch(task.id, { followUpUntil: null });
      }
    }
  }
  return { checked, updated, completed };
}
