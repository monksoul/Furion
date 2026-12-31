import { act, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { applyTestTokens, resetConsoleSession, signIn } from '../support/render';
import { renderTaskActions, stubFetchRoutes } from './task-actions-harness';

function onlyTask() {
  return useTasks.getState().tasks[0];
}

const HOST_HEALTH = (instanceId: string, startedAtUtc: string) => ({
  path: 'health',
  body: { instanceId, startedAtUtc, status: 'healthy', totalDurationMs: 4, checks: [] },
});
const HEALTHY = HOST_HEALTH('instance-old', '2026-01-01T00:00:00Z');

describe('受管重启任务', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    useTasks.setState({ tasks: [] });
    useUi.setState({ attentionOpen: false, taskTrayOpen: false });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    useTasks.setState({ tasks: [] });
  });

  it('202 且已确认交接：提示已交接并禁止立即重试', async () => {
    stubFetchRoutes([
      {
        method: 'POST',
        path: 'host/restart',
        status: 202,
        body: { restarted: true, failureReason: null, handoverCommitted: true },
      },
      HEALTHY,
    ]);
    const { result } = renderTaskActions();

    act(() => {
      void result.current.startRestart();
    });
    await waitFor(() => expect(onlyTask()?.status).toBe('accepted'), { timeout: 8000 });

    const task = onlyTask();
    expect(task?.stage).toBe('stage.accepted');
    expect(task?.resultState).toBe('healthy');
    expect(task?.error?.code).toBe('console.restart_handover_committed');
    expect(task?.error?.messageKey).toBe('task.restartHandoverCommitted');
    expect(task?.error?.nextStepKey).toBe('task.restartHandoverCommittedNext');
    expect(useUi.getState().taskTrayOpen).toBe(false);
  });

  it('202 仅受理：等待 /health 确认且禁止立即重试', async () => {
    stubFetchRoutes([
      {
        method: 'POST',
        path: 'host/restart',
        status: 202,
        body: { restarted: true, failureReason: null, handoverCommitted: false },
      },
      HEALTHY,
    ]);
    const { result } = renderTaskActions();

    act(() => {
      void result.current.startRestart();
    });
    await waitFor(() => expect(onlyTask()?.status).toBe('accepted'), { timeout: 8000 });

    const task = onlyTask();
    expect(task?.error?.code).toBe('console.restart_accepted');
    expect(task?.error?.messageKey).toBe('task.restartAcceptedWaiting');
    expect(task?.error?.nextStepKey).toBe('task.restartAcceptedWaitingNext');
    expect(useUi.getState().taskTrayOpen).toBe(false);
  });

  it('202 后健康中断再恢复：判定重启成功并记录前后实例身份', async () => {
    stubFetchRoutes([
      {
        method: 'POST',
        path: 'host/restart',
        status: 202,
        body: { restarted: true, failureReason: null, handoverCommitted: true },
      },
      { ...HOST_HEALTH('instance-old', '2026-01-01T00:00:00Z'), once: true },
      { path: 'health', status: 503, body: { code: 'test.unavailable' }, once: true },
      HOST_HEALTH('instance-new', '2026-01-02T00:00:00Z'),
    ]);
    const { result } = renderTaskActions();

    act(() => {
      void result.current.startRestart();
    });
    await waitFor(() => expect(onlyTask()?.status).toBe('success'), { timeout: 8000 });

    const task = onlyTask();
    expect(task?.stage).toBe('stage.restarted');
    expect(task?.resultState).toBe('healthy');
    expect(task?.error).toBeNull();
    expect(task?.instanceIdBefore).toBe('instance-old');
    expect(task?.instanceIdAfter).toBe('instance-new');
    expect(task?.hostStartedAtUtc).toBe('2026-01-02T00:00:00Z');
  });

  it('202 后健康未中断但宿主实例已变化：判定重启成功', async () => {
    stubFetchRoutes([
      { ...HOST_HEALTH('instance-old', '2026-01-01T00:00:00Z'), once: true },
      {
        method: 'POST',
        path: 'host/restart',
        status: 202,
        body: { restarted: true, failureReason: null, handoverCommitted: false },
      },
      HOST_HEALTH('instance-new', '2026-01-02T00:00:00Z'),
    ]);
    const { result } = renderTaskActions();

    act(() => {
      void result.current.startRestart();
    });
    await waitFor(() => expect(onlyTask()?.status).toBe('success'), { timeout: 8000 });

    const task = onlyTask();
    expect(task?.stage).toBe('stage.restarted');
    expect(task?.resultState).toBe('healthy');
    expect(task?.error).toBeNull();
    expect(task?.instanceIdBefore).toBe('instance-old');
    expect(task?.instanceIdAfter).toBe('instance-new');
  });

  it('缺少 health.view 时按已确认交代替换提示', async () => {
    signIn({ healthView: false });
    const requested = stubFetchRoutes([
      {
        method: 'POST',
        path: 'host/restart',
        status: 202,
        body: { restarted: true, failureReason: null, handoverCommitted: true },
      },
    ]);
    const { result } = renderTaskActions();

    act(() => {
      void result.current.startRestart();
    });
    await waitFor(() => expect(onlyTask()?.status).toBe('accepted'), { timeout: 5000 });

    const task = onlyTask();
    expect(task?.error?.code).toBe('console.restart_unverified_no_health');
    expect(task?.error?.messageKey).toBe('task.restartHandoverCommittedNoHealth');
    expect(task?.error?.nextStepKey).toBe('task.restartNoHealthNext');
    expect(requested.some((entry) => entry.includes('/health'))).toBe(false);
  });

  it('503 且 handoverCommitted=false：可重试失败', async () => {
    stubFetchRoutes([
      {
        method: 'POST',
        path: 'host/restart',
        status: 503,
        body: { restarted: false, failureReason: 'address in use', handoverCommitted: false },
      },
    ]);
    const { result } = renderTaskActions();

    act(() => {
      void result.current.startRestart();
    });
    await waitFor(() => expect(onlyTask()?.status).toBe('error'));

    const task = onlyTask();
    expect(task?.stage).toBe('stage.restartFailed');
    expect(task?.error?.code).toBe('console.restart_failed');
    expect(task?.error?.message).toBe('address in use');
    expect(task?.error?.messageKey).toBe('errors.restartFailed.message');
    expect(task?.error?.nextStepKey).toBe('errors.restartFailed.next');
  });

  it('503 且 handoverCommitted=true：按已交接处理且不打开失败提示', async () => {
    stubFetchRoutes([
      {
        method: 'POST',
        path: 'host/restart',
        status: 503,
        body: { restarted: false, failureReason: 'readiness timeout', handoverCommitted: true },
      },
      HEALTHY,
    ]);
    const { result } = renderTaskActions();

    act(() => {
      void result.current.startRestart();
    });
    await waitFor(() => expect(onlyTask()?.status).toBe('accepted'), { timeout: 8000 });

    const task = onlyTask();
    expect(task?.stage).toBe('stage.accepted');
    expect(task?.error?.code).toBe('console.restart_handover_committed');
    expect(task?.error?.messageKey).toBe('task.restartHandoverCommitted');
    expect(useUi.getState().taskTrayOpen).toBe(false);
  });

  it('503 缺少 handoverCommitted（旧宿主）：保守处理，不当作可重试失败', async () => {
    stubFetchRoutes([
      {
        method: 'POST',
        path: 'host/restart',
        status: 503,
        body: { restarted: false, failureReason: 'legacy failure' },
      },
      HEALTHY,
    ]);
    const { result } = renderTaskActions();

    act(() => {
      void result.current.startRestart();
    });
    await waitFor(() => expect(onlyTask()?.status).toBe('accepted'), { timeout: 8000 });

    const task = onlyTask();
    expect(task?.error?.code).toBe('console.restart_handover_unknown');
    expect(task?.error?.messageKey).toBe('task.restartHandoverUnknown');
    expect(task?.error?.nextStepKey).toBe('task.restartHandoverUnknownNext');
    expect(useUi.getState().taskTrayOpen).toBe(false);
  });

  it('503 code=host.restart_failed：按可重试失败处理且 code 优先于 handoverCommitted', async () => {
    stubFetchRoutes([
      {
        method: 'POST',
        path: 'host/restart',
        status: 503,
        body: {
          restarted: false,
          failureReason: 'process path unavailable',
          handoverCommitted: true,
          code: 'host.restart_failed',
        },
      },
    ]);
    const { result } = renderTaskActions();

    act(() => {
      void result.current.startRestart();
    });
    await waitFor(() => expect(onlyTask()?.status).toBe('error'));

    const task = onlyTask();
    expect(task?.stage).toBe('stage.restartFailed');
    expect(task?.error?.code).toBe('console.restart_failed');
    expect(task?.error?.messageKey).toBe('errors.restartFailed.message');
  });

  it('503 code=host.restart_handover_committed：按已交接处理且不重试', async () => {
    stubFetchRoutes([
      {
        method: 'POST',
        path: 'host/restart',
        status: 503,
        body: {
          restarted: false,
          failureReason: 'readiness timeout',
          handoverCommitted: false,
          code: 'host.restart_handover_committed',
        },
      },
      HEALTHY,
    ]);
    const { result } = renderTaskActions();

    act(() => {
      void result.current.startRestart();
    });
    await waitFor(() => expect(onlyTask()?.status).toBe('accepted'), { timeout: 8000 });

    const task = onlyTask();
    expect(task?.error?.code).toBe('console.restart_handover_committed');
    expect(task?.error?.messageKey).toBe('task.restartHandoverCommitted');
    expect(useUi.getState().taskTrayOpen).toBe(false);
  });

  it('503 code=host.restart_in_progress：等待 /health 且不重复提交', async () => {
    stubFetchRoutes([
      {
        method: 'POST',
        path: 'host/restart',
        status: 503,
        body: {
          restarted: false,
          failureReason: 'a restart is already in progress',
          code: 'host.restart_in_progress',
        },
      },
      HEALTHY,
    ]);
    const { result } = renderTaskActions();

    act(() => {
      void result.current.startRestart();
    });
    await waitFor(() => expect(onlyTask()?.status).toBe('accepted'), { timeout: 8000 });

    const task = onlyTask();
    expect(task?.error?.code).toBe('console.restart_in_progress');
    expect(task?.error?.messageKey).toBe('task.restartInProgress');
    expect(task?.error?.nextStepKey).toBe('task.restartInProgressNext');
    expect(useUi.getState().taskTrayOpen).toBe(false);
  });
});
