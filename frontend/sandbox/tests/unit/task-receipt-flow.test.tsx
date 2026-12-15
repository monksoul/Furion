import { act } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { applyTestTokens, resetConsoleSession } from '../support/render';
import {
  EMPTY_LEDGERS,
  ENABLED_DETAIL,
  ENABLED_ROW,
  pluginDetailWithState,
  renderTaskActions,
  stubFetchRoutes,
} from './task-actions-harness';

function onlyTask() {
  return useTasks.getState().tasks[0];
}

describe('生命周期任务回执', () => {
  beforeEach(() => {
    applyTestTokens();
    useTasks.setState({ tasks: [] });
    useUi.setState({ attentionOpen: false, taskTrayOpen: false });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    useTasks.setState({ tasks: [] });
  });

  it('启用后回读为 enabled 时结论为完成', async () => {
    stubFetchRoutes([
      { method: 'POST', path: 'plugins/demo/enable', body: { plugins: ['demo'], state: 'completed' } },
      { path: 'plugins/demo', body: ENABLED_DETAIL },
      ...EMPTY_LEDGERS,
      { path: 'plugins', body: { items: [ENABLED_ROW] } },
    ]);
    const { result } = renderTaskActions();

    await act(async () => {
      await result.current.startLifecycle('enable', { pluginId: 'demo', name: 'Demo', system: false }, false);
    });

    const task = onlyTask();
    expect(task?.status).toBe('success');
    expect(task?.stage).toBe('stage.completed');
    expect(task?.receipt?.outcome).toBe('completed');
    expect(task?.receipt?.messageKey).toBe('task.receipt.enabled');
    expect(task?.resultPlugins).toEqual(['demo']);
    expect(task?.resultState).toBe('completed');
    expect(task?.error).toBeNull();
    expect(task?.followUpUntil).toBeUndefined();
  });

  it('重载完成后进入后台确认窗口', async () => {
    stubFetchRoutes([
      { method: 'POST', path: 'plugins/demo/reload', body: { plugins: ['demo'], state: 'completed' } },
      { path: 'plugins/demo', body: ENABLED_DETAIL },
      ...EMPTY_LEDGERS,
      { path: 'plugins', body: { items: [ENABLED_ROW] } },
    ]);
    const { result } = renderTaskActions();

    await act(async () => {
      await result.current.startLifecycle('reload', { pluginId: 'demo', name: 'Demo', system: false }, false);
    });

    const task = onlyTask();
    expect(task?.status).toBe('success');
    expect(task?.receipt?.outcome).toBe('completed');
    expect(task?.followUpUntil).toBeGreaterThan(Date.now());
  });

  it('禁用后回读仍存在 disable 待重启时结论为待重启', async () => {
    stubFetchRoutes([
      { method: 'POST', path: 'plugins/demo/disable', body: { plugins: ['demo'], state: 'completed' } },
      { path: 'plugins/demo', body: pluginDetailWithState('disabled') },
      { path: 'plugins/pending-restarts', body: [{ pluginId: 'demo', version: '1.0.0', reason: 'disable' }] },
      { path: 'plugins/pending-cleanup', body: [] },
      { path: 'plugins/cleanup-dead-letters', body: [] },
      { path: 'plugins/residue', body: [] },
      { path: 'plugins', body: { items: [{ ...ENABLED_ROW, state: 'disabled' as const }] } },
    ]);
    const { result } = renderTaskActions();

    await act(async () => {
      await result.current.startLifecycle('disable', { pluginId: 'demo', name: 'Demo', system: false }, true);
    });

    const task = onlyTask();
    expect(task?.status).toBe('pending');
    expect(task?.stage).toBe('stage.pendingRestart');
    expect(task?.receipt?.outcome).toBe('pending-restart');
    expect(task?.receipt?.messageKey).toBe('task.receipt.disabledPendingRestart');
    expect(task?.receipt?.reason).toBe('disable');
    expect(task?.receipt?.nextStepKey).toBe('task.receipt.restartHost');
    expect(useUi.getState().taskTrayOpen).toBe(true);
  });

  it('卸载后出现清理死信时结论为需人工处理', async () => {
    stubFetchRoutes([
      { method: 'DELETE', path: 'plugins/demo', body: { plugins: ['demo'], state: 'uninstalling' } },
      { path: 'plugins/cleanup-dead-letters', body: [{ pluginId: 'demo', attempts: 10 }] },
      { path: 'plugins/pending-restarts', body: [] },
      { path: 'plugins/pending-cleanup', body: [] },
      { path: 'plugins/residue', body: [] },
      { path: 'plugins', body: { items: [] } },
    ]);
    const { result } = renderTaskActions();

    await act(async () => {
      await result.current.startLifecycle('uninstall', { pluginId: 'demo', name: 'Demo', system: false }, false);
    });

    const task = onlyTask();
    expect(task?.status).toBe('blocked');
    expect(task?.stage).toBe('stage.cleanupBlocked');
    expect(task?.receipt?.outcome).toBe('cleanup-blocked');
    expect(task?.receipt?.nextStepKey).toBe('task.receipt.manualCleanup');
  });

  it('卸载回执只有 uninstalling 且台账读不到时显示已受理而非完成', async () => {
    stubFetchRoutes([
      { method: 'DELETE', path: 'plugins/demo', body: { plugins: ['demo'], state: 'uninstalling' } },
      { path: 'plugins/pending-restarts', body: [] },
      { path: 'plugins/cleanup-dead-letters', body: [] },
      { path: 'plugins/residue', body: [] },
      { path: 'plugins', body: { items: [] } },
    ]);
    const { result } = renderTaskActions();

    await act(async () => {
      await result.current.startLifecycle('uninstall', { pluginId: 'demo', name: 'Demo', system: false }, false);
    });

    const task = onlyTask();
    expect(task?.status).toBe('accepted');
    expect(task?.stage).toBe('stage.uninstalling');
    expect(task?.resultState).toBe('uninstalling');
    expect(task?.receipt?.messageKey).toBe('task.receipt.uninstallEvidenceMissing');
  });
});
