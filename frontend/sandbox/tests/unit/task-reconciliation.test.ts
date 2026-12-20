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
  shape: 'inProcess' as const,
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

function completedReloadTask(followUpUntil: number) {
  return {
    ...buildTaskRecord({
      kind: 'reload',
      targetId: 'demo',
      targetLabel: 'Demo',
      status: 'success',
      stage: 'stage.completed',
    }),
    followUpUntil,
    receipt: {
      outcome: 'completed' as const,
      messageKey: 'task.receipt.reloaded',
      caveatKey: null,
      nextStepKey: null,
      reason: null,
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

  it('后台确认发现待重启时更新回执并结束确认', async () => {
    useTasks.setState({ tasks: [completedReloadTask(Date.now() + 25_000)] });
    readEvidenceMock.mockResolvedValue(
      evidence({
        row: enabledRow,
        pendingRestarts: [{ pluginId: 'demo', version: '1.0.0', reason: 'unload' }],
      }),
    );

    const result = await reconcileOpenTasks();

    const task = useTasks.getState().tasks[0];
    expect(result.updated).toBe(1);
    expect(task?.status).toBe('pending');
    expect(task?.receipt?.outcome).toBe('pending-restart');
    expect(task?.followUpUntil).toBeNull();
  });

  it('后台确认无变化时保留截止时刻并在到期后停止读取', async () => {
    const deadline = Date.now() + 25_000;
    useTasks.setState({ tasks: [completedReloadTask(deadline)] });
    readEvidenceMock.mockResolvedValue(evidence({ row: enabledRow }));

    await reconcileOpenTasks();

    const task = useTasks.getState().tasks[0];
    expect(task?.followUpUntil).toBe(deadline);
    expect(task?.receipt?.outcome).toBe('completed');

    useTasks.setState({ tasks: [{ ...task!, followUpUntil: Date.now() - 1 }] });
    readEvidenceMock.mockClear();
    const result = await reconcileOpenTasks();

    expect(result.checked).toBe(0);
    expect(readEvidenceMock).not.toHaveBeenCalled();
    expect(useTasks.getState().tasks[0]?.followUpUntil).toBeNull();
  });

  it('已完成任务不因插件被重新启用而降级为待确认', async () => {
    const deadline = Date.now() + 25_000;
    const previous = completedReloadTask(deadline);
    useTasks.setState({
      tasks: [
        {
          ...previous,
          kind: 'disable',
          receipt: { ...previous.receipt!, messageKey: 'task.receipt.disabled' },
        },
      ],
    });
    readEvidenceMock.mockResolvedValue(evidence({ row: enabledRow }));

    const result = await reconcileOpenTasks();

    const task = useTasks.getState().tasks[0];
    expect(result.updated).toBe(0);
    expect(task?.status).toBe('success');
    expect(task?.receipt?.outcome).toBe('completed');
    expect(task?.receipt?.messageKey).toBe('task.receipt.disabled');
    expect(task?.followUpUntil).toBe(deadline);
  });

  it('卸载收到明确的残留报告后结束后台确认', async () => {
    const task = {
      ...buildTaskRecord({
        kind: 'uninstall',
        targetId: 'demo',
        targetLabel: 'Demo',
        status: 'success',
        stage: 'stage.completed',
      }),
      followUpUntil: Date.now() + 25_000,
      receipt: {
        outcome: 'completed' as const,
        messageKey: 'task.receipt.uninstalledNoReport',
        caveatKey: 'task.receipt.caveatNoResidueReport',
        nextStepKey: null,
        reason: null,
        targetVersion: null,
        detail: null,
      },
    };
    useTasks.setState({ tasks: [task] });
    readEvidenceMock.mockResolvedValue(
      evidence({
        residues: [
          {
            pluginId: 'demo',
            status: 'clean',
            checkedAtUtc: '2026-12-16T00:00:00Z',
            staleBackup: false,
            leaks: [],
            probes: [],
            suspectedCauses: [],
          },
        ],
      }),
    );

    await reconcileOpenTasks();

    const updated = useTasks.getState().tasks[0];
    expect(updated?.status).toBe('success');
    expect(updated?.receipt?.messageKey).toBe('task.receipt.uninstalled');
    expect(updated?.followUpUntil).toBeNull();
  });

  it('后台确认发现旧装载上下文待重启时更新回执并结束确认', async () => {
    const deadline = Date.now() + 25_000;
    useTasks.setState({
      tasks: [
        {
          ...buildTaskRecord({
            kind: 'upgrade',
            targetId: 'demo',
            targetLabel: 'Demo',
            status: 'accepted',
            stage: 'stage.accepted',
            versionBefore: '1.0.0',
          }),
          followUpUntil: deadline,
          receipt: {
            outcome: 'accepted',
            messageKey: 'task.receipt.upgradeUnconfirmed',
            caveatKey: null,
            nextStepKey: 'task.receipt.checkEvents',
            reason: null,
            targetVersion: null,
            detail: null,
          },
        },
      ],
    });
    readEvidenceMock.mockResolvedValue(
      evidence({
        row: enabledRow,
        versionBefore: '1.0.0',
        pendingRestarts: [{ pluginId: 'demo', version: '1.0.0', reason: 'unload' }],
      }),
    );

    const result = await reconcileOpenTasks();

    const task = useTasks.getState().tasks[0];
    expect(result).toEqual({ checked: 1, updated: 1, completed: 0 });
    expect(task?.status).toBe('pending');
    expect(task?.stage).toBe('stage.pendingRestart');
    expect(task?.receipt?.outcome).toBe('pending-restart');
    expect(task?.receipt?.messageKey).toBe('task.receipt.upgradePendingRestart');
    expect(task?.receipt?.reason).toBe('unload');
    expect(task?.followUpUntil).toBeNull();
  });

  it('后台确认同版本重装已生效时转为完成', async () => {
    useTasks.setState({
      tasks: [
        {
          ...buildTaskRecord({
            kind: 'upgrade',
            targetId: 'demo',
            targetLabel: 'Demo',
            status: 'accepted',
            stage: 'stage.accepted',
            versionBefore: '1.0.0',
          }),
          followUpUntil: Date.now() + 25_000,
          receipt: {
            outcome: 'accepted',
            messageKey: 'task.receipt.upgradeUnconfirmed',
            caveatKey: null,
            nextStepKey: 'task.receipt.checkEvents',
            reason: null,
            targetVersion: null,
            detail: null,
          },
        },
      ],
    });
    readEvidenceMock.mockResolvedValue(evidence({ row: enabledRow, versionBefore: '1.0.0' }));

    const result = await reconcileOpenTasks();

    const task = useTasks.getState().tasks[0];
    expect(result).toEqual({ checked: 1, updated: 1, completed: 1 });
    expect(task?.status).toBe('success');
    expect(task?.receipt?.outcome).toBe('completed');
    expect(task?.receipt?.messageKey).toBe('task.receipt.upgradedSameVersion');
  });
});
