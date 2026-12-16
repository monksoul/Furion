import { beforeEach, describe, expect, it } from 'vitest';
import { isTaskFollowUpVisible, startTaskFollowUp } from '@/features/tasks/task-follow-up';
import { buildTaskRecord } from '@/features/tasks/task-updates';
import type { OperationReceipt } from '@/lib/tasks/receipt';
import { useTasks, type TaskRecord } from '@/stores/tasks';

function receipt(outcome: OperationReceipt['outcome'], caveatKey: string | null = null): OperationReceipt {
  return {
    outcome,
    messageKey: 'task.receipt.reloaded',
    caveatKey,
    nextStepKey: null,
    reason: null,
    targetVersion: null,
    detail: null,
  };
}

function task(receiptValue: OperationReceipt): TaskRecord {
  return {
    ...buildTaskRecord({
      kind: 'reload',
      targetId: 'demo',
      targetLabel: 'Demo',
      status: 'success',
      stage: 'stage.completed',
    }),
    receipt: receiptValue,
  };
}

describe('任务后台确认', () => {
  beforeEach(() => {
    useTasks.setState({ tasks: [] });
  });

  it('已完成的回执也会设置后台确认窗口', () => {
    const record = task(receipt('completed'));
    useTasks.setState({ tasks: [record] });

    startTaskFollowUp(record.id, record.receipt);

    const updated = useTasks.getState().tasks[0];
    expect(updated?.followUpUntil).toBeGreaterThan(Date.now());
    expect(isTaskFollowUpVisible(updated!)).toBe(false);
  });

  it('待确认和待清理回执显示后台确认进度', () => {
    const accepted = task(receipt('accepted'));
    useTasks.setState({ tasks: [accepted] });
    startTaskFollowUp(accepted.id, accepted.receipt);
    expect(isTaskFollowUpVisible(useTasks.getState().tasks[0]!)).toBe(true);

    const cleanup = task(receipt('pending-cleanup'));
    useTasks.setState({ tasks: [cleanup] });
    startTaskFollowUp(cleanup.id, cleanup.receipt);
    expect(isTaskFollowUpVisible(useTasks.getState().tasks[0]!)).toBe(true);
  });

  it('已明确的待重启和清理阻塞回执不启动后台确认', () => {
    const pending = task(receipt('pending-restart'));
    const blocked = task(receipt('cleanup-blocked'));
    useTasks.setState({ tasks: [pending, blocked] });

    startTaskFollowUp(pending.id, pending.receipt);
    startTaskFollowUp(blocked.id, blocked.receipt);

    expect(useTasks.getState().tasks.map((item) => item.followUpUntil)).toEqual([undefined, undefined]);
  });

  it('同一插件的新任务会结束旧任务的后台确认', () => {
    const previous = task(receipt('completed'));
    useTasks.setState({ tasks: [previous] });
    startTaskFollowUp(previous.id, previous.receipt);

    const next = task(receipt('completed'));
    useTasks.getState().add(next);

    const state = useTasks.getState().tasks;
    expect(state.find((item) => item.id === previous.id)?.followUpUntil).toBeNull();
    expect(state.find((item) => item.id === next.id)?.followUpUntil).toBeUndefined();
  });
});
