import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { OperationEvidence } from '@/lib/tasks/receipt';
import { buildTaskRecord } from '@/features/tasks/task-updates';
import { useTasks } from '@/stores/tasks';

const readEvidenceMock = vi.hoisted(() => vi.fn());
vi.mock('@/features/tasks/receipt-runner', () => ({
  readEvidence: readEvidenceMock,
}));

import { reconcileOpenTasks } from '@/features/tasks/task-reconciliation';

function evidence(overrides: Partial<OperationEvidence> = {}): OperationEvidence {
  return {
    pluginId: 'demo',
    row: null,
    detail: null,
    pendingRestarts: [],
    pendingCleanup: [],
    deadLetters: [],
    residues: [],
    versionBefore: null,
    reads: {
      list: true,
      detail: true,
      pendingRestarts: true,
      pendingCleanup: true,
      deadLetters: true,
      residue: true,
    },
    ...overrides,
  };
}

const enabledRow = {
  pluginId: 'demo',
  name: 'Demo',
  version: '1.0.0',
  state: 'enabled' as const,
  source: 'installed' as const,
  slot: 'plugin' as const,
  system: false,
  iconUrl: null,
  publicPath: null,
};

function pendingReloadTask() {
  return {
    ...buildTaskRecord({
      kind: 'reload',
      targetId: 'demo',
      targetLabel: 'Demo',
      status: 'pending',
      stage: 'stage.pendingRestart',
    }),
    receipt: {
      outcome: 'pending-restart' as const,
      messageKey: 'task.receipt.reloadedPendingRestart',
      caveatKey: null,
      nextStepKey: 'task.receipt.restartHost',
      reason: 'unload',
      targetVersion: null,
      detail: null,
    },
  };
}

describe('任务收尾复核', () => {
  beforeEach(() => {
    readEvidenceMock.mockReset();
    useTasks.setState({ tasks: [] });
  });

  it('宿主重启后旧副本已回收，待重启任务转为完成', async () => {
    useTasks.setState({ tasks: [pendingReloadTask()] });
    readEvidenceMock.mockResolvedValue(evidence({ row: enabledRow }));

    const result = await reconcileOpenTasks();

    const task = useTasks.getState().tasks[0];
    expect(result).toEqual({ checked: 1, updated: 1, completed: 1 });
    expect(task?.status).toBe('success');
    expect(task?.stage).toBe('stage.completed');
    expect(task?.receipt?.outcome).toBe('completed');
    expect(task?.error).toBeNull();
  });

  it('台账仍有待清理项时保持待处理并更新原因', async () => {
    useTasks.setState({
      tasks: [
        {
          ...buildTaskRecord({
            kind: 'uninstall',
            targetId: 'demo',
            targetLabel: 'Demo',
            status: 'accepted',
            stage: 'stage.accepted',
          }),
        },
      ],
    });
    readEvidenceMock.mockResolvedValue(evidence({ pendingCleanup: ['demo'] }));

    const result = await reconcileOpenTasks();

    const task = useTasks.getState().tasks[0];
    expect(result).toEqual({ checked: 1, updated: 1, completed: 0 });
    expect(task?.status).toBe('pending');
    expect(task?.receipt?.outcome).toBe('pending-cleanup');
    expect(task?.receipt?.messageKey).toBe('task.receipt.cleanupPending');
  });

  it('卸载任务在插件消失且台账为空时转为完成，并保留报告缺失说明', async () => {
    useTasks.setState({
      tasks: [
        {
          ...buildTaskRecord({
            kind: 'uninstall',
            targetId: 'demo',
            targetLabel: 'Demo',
            status: 'accepted',
            stage: 'stage.accepted',
          }),
        },
      ],
    });
    readEvidenceMock.mockResolvedValue(evidence());

    await reconcileOpenTasks();

    const task = useTasks.getState().tasks[0];
    expect(task?.status).toBe('success');
    expect(task?.receipt?.messageKey).toBe('task.receipt.uninstalledNoReport');
    expect(task?.receipt?.caveatKey).toBe('task.receipt.caveatNoResidueReport');
  });

  it('进行中的任务与重启任务不参与回读', async () => {
    useTasks.setState({
      tasks: [
        buildTaskRecord({
          kind: 'reload',
          targetId: 'demo',
          targetLabel: 'Demo',
          status: 'running',
          stage: 'stage.reloading',
        }),
        buildTaskRecord({
          kind: 'restart',
          targetId: null,
          targetLabel: 'host',
          status: 'success',
          stage: 'stage.restarted',
        }),
      ],
    });

    const result = await reconcileOpenTasks();

    expect(result).toEqual({ checked: 0, updated: 0, completed: 0 });
    expect(readEvidenceMock).not.toHaveBeenCalled();
  });

  it('并发调用只执行一轮回读', async () => {
    useTasks.setState({ tasks: [pendingReloadTask()] });
    readEvidenceMock.mockResolvedValue(evidence({ row: enabledRow }));

    const [first, second] = await Promise.all([reconcileOpenTasks(), reconcileOpenTasks()]);

    expect(first).toEqual(second);
    expect(readEvidenceMock).toHaveBeenCalledTimes(1);
  });

  it('中断的已提交任务在启动回读时重新判定', async () => {
    useTasks.setState({
      tasks: [
        buildTaskRecord({
          kind: 'reload',
          targetId: 'demo',
          targetLabel: 'Demo',
          status: 'interrupted',
          stage: 'stage.interrupted',
        }),
      ],
    });
    readEvidenceMock.mockResolvedValue(evidence({ row: enabledRow }));

    const result = await reconcileOpenTasks();

    expect(result.checked).toBe(1);
    expect(readEvidenceMock).toHaveBeenCalledTimes(1);
    expect(useTasks.getState().tasks[0]?.status).toBe('success');
  });

  it('回读证据为空时不改动任务', async () => {
    useTasks.setState({ tasks: [pendingReloadTask()] });
    readEvidenceMock.mockResolvedValue(null);

    const result = await reconcileOpenTasks();

    expect(result).toEqual({ checked: 1, updated: 0, completed: 0 });
    expect(useTasks.getState().tasks[0]?.status).toBe('pending');
  });
});
