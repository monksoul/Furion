'use client';

import { useEffect } from 'react';
import { mutate } from 'swr';
import { apiKeys } from '@/lib/api/keys';
import { refreshAttentionSurfaces, refreshPluginSurfaces } from '@/lib/api/invalidation';
import type { OperationReceipt } from '@/lib/tasks/receipt';
import { useSession } from '@/stores/session';
import { useTasks, type TaskRecord } from '@/stores/tasks';
import { reconcileOpenTasks } from './task-reconciliation';

/** 后台确认窗口，25 秒 */
const FOLLOW_UP_WINDOW_MS = 25_000;

/** 首次后台确认延迟，600 毫秒 */
const FOLLOW_UP_INITIAL_DELAY_MS = 600;

/** 后台确认间隔上限，3000 毫秒 */
const FOLLOW_UP_MAX_DELAY_MS = 3000;

/** 可继续观察后台状态的回执结论 */
function canContinueFollowUp(receipt: OperationReceipt | null): boolean {
  return (
    receipt !== null &&
    (receipt.outcome === 'completed' || receipt.outcome === 'accepted' || receipt.outcome === 'pending-cleanup')
  );
}

/** 开始后台确认并设置截止时刻 */
export function startTaskFollowUp(taskId: string, receipt: OperationReceipt | null): void {
  if (!canContinueFollowUp(receipt)) return;
  useTasks.getState().patch(taskId, { followUpUntil: Date.now() + FOLLOW_UP_WINDOW_MS });
}

/** 判断任务是否需要显示后台确认进度 */
export function isTaskFollowUpVisible(task: TaskRecord): boolean {
  if (typeof task.followUpUntil !== 'number' || task.followUpUntil <= 0) return false;
  if (task.receipt === null) return false;
  return (
    task.receipt.outcome === 'accepted' ||
    task.receipt.outcome === 'pending-cleanup' ||
    task.receipt.caveatKey === 'task.receipt.caveatNoResidueReport'
  );
}

/** 执行一次后台确认并刷新受影响的页面数据 */
export async function checkTaskFollowUpNow(): Promise<void> {
  const result = await reconcileOpenTasks();
  if (result.updated === 0) return;
  refreshPluginSurfaces();
  refreshAttentionSurfaces();
  void mutate(apiKeys.bootstrap);
}

/** 后台确认期间按退避间隔复核任务 */
export function useTaskFollowUpObserver(): void {
  const authenticated = useSession((state) => state.status === 'authenticated');
  const signature = useTasks((state) =>
    state.tasks
      .filter((task) => typeof task.followUpUntil === 'number' && task.followUpUntil > 0)
      .map((task) => `${task.id}:${task.followUpUntil}`)
      .join('|'),
  );
  useEffect(() => {
    if (!authenticated || signature.length === 0) return;
    let cancelled = false;
    let timer: ReturnType<typeof setTimeout> | undefined;
    let delay = FOLLOW_UP_INITIAL_DELAY_MS;
    const run = async (): Promise<void> => {
      await checkTaskFollowUpNow();
      if (cancelled) return;
      if (!useTasks.getState().tasks.some((task) => typeof task.followUpUntil === 'number' && task.followUpUntil > 0))
        return;
      timer = setTimeout(() => {
        void run();
      }, delay);
      delay = Math.min(Math.round(delay * 1.6), FOLLOW_UP_MAX_DELAY_MS);
    };
    timer = setTimeout(() => {
      void run();
    }, delay);
    return () => {
      cancelled = true;
      if (timer !== undefined) clearTimeout(timer);
    };
  }, [authenticated, signature]);
}
