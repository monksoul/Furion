import { act, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { applyTestTokens, resetConsoleSession, signIn } from '../support/render';
import { renderTaskActions, stubFetchRoutes } from './task-actions-harness';

function onlyTask() {
  return useTasks.getState().tasks[0];
}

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

  it('没有 202 且健康检查未中断时结论为已受理待确认', async () => {
    stubFetchRoutes([
      { method: 'POST', path: 'host/restart', body: { restarted: false, failureReason: null } },
      { path: 'health', body: { status: 'healthy', totalDurationMs: 4, checks: [] } },
    ]);
    const { result } = renderTaskActions();

    act(() => {
      void result.current.startRestart();
    });
    await waitFor(() => expect(onlyTask()?.status).toBe('accepted'), { timeout: 5000 });

    const task = onlyTask();
    expect(task?.stage).toBe('stage.accepted');
    expect(task?.error?.code).toBe('console.restart_unconfirmed');
    expect(task?.error?.messageKey).toBe('task.restartUnconfirmed');
    expect(task?.resultState).toBe('healthy');
    expect(task?.receipt).toBeNull();
  });

  it('收到 202 但健康未中断时结论为已受理待确认', async () => {
    stubFetchRoutes([
      { method: 'POST', path: 'host/restart', status: 202, body: { restarted: true, failureReason: null } },
      { path: 'health', body: { status: 'healthy', totalDurationMs: 4, checks: [] } },
    ]);
    const { result } = renderTaskActions();

    act(() => {
      void result.current.startRestart();
    });
    await waitFor(() => expect(onlyTask()?.status).toBe('accepted'), { timeout: 5000 });

    const task = onlyTask();
    expect(task?.stage).toBe('stage.accepted');
    expect(task?.error?.code).toBe('console.restart_unconfirmed');
    expect(task?.error?.messageKey).toBe('task.restartUnconfirmed');
    expect(task?.resultState).toBe('healthy');
  });

  it('收到 202 且健康中断后恢复时判定重启成功', async () => {
    stubFetchRoutes([
      { method: 'POST', path: 'host/restart', status: 202, body: { restarted: true, failureReason: null } },
      { path: 'health', status: 503, body: { code: 'test.unavailable' }, once: true },
      { path: 'health', body: { status: 'healthy', totalDurationMs: 4, checks: [] } },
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
  });

  it('缺少 health.view 时跳过健康轮询并按已受理未核对呈现', async () => {
    signIn({ healthView: false });
    const requested = stubFetchRoutes([
      { method: 'POST', path: 'host/restart', status: 202, body: { restarted: true, failureReason: null } },
    ]);
    const { result } = renderTaskActions();

    act(() => {
      void result.current.startRestart();
    });
    await waitFor(() => expect(onlyTask()?.status).toBe('accepted'), { timeout: 5000 });

    const task = onlyTask();
    expect(task?.error?.code).toBe('console.restart_unverified_no_health');
    expect(task?.error?.messageKey).toBe('task.restartAcceptedNoHealth');
    expect(requested.some((entry) => entry.includes('/health'))).toBe(false);
  });

  it('宿主返回 503 时任务失败并保留宿主给出的原因', async () => {
    stubFetchRoutes([
      {
        method: 'POST',
        path: 'host/restart',
        status: 503,
        body: { code: 'host.restart_failed', failureReason: 'address in use' },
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
    expect(useUi.getState().taskTrayOpen).toBe(true);
  });
});
