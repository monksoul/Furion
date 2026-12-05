import { act } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { TaskTray } from '@/components/shell/TaskTray';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { applyTestTokens, renderWithIntl, resetConsoleSession } from '../support/render';

const reconcileMock = vi.hoisted(() => vi.fn());
vi.mock('@/features/tasks/task-reconciliation', () => ({
  reconcileOpenTasks: reconcileMock,
}));

describe('任务托盘打开时复核', () => {
  beforeEach(() => {
    applyTestTokens();
    reconcileMock.mockReset();
    useTasks.setState({ tasks: [] });
    useUi.setState({ attentionOpen: false, taskTrayOpen: false, paletteOpen: false, shortcutsOpen: false });
  });

  afterEach(() => {
    resetConsoleSession();
    useTasks.setState({ tasks: [] });
    useUi.setState({ attentionOpen: false, taskTrayOpen: false, paletteOpen: false, shortcutsOpen: false });
  });

  it('托盘从关闭变为打开时触发一次复核', async () => {
    renderWithIntl(<TaskTray locale="zh-CN" />);
    expect(reconcileMock).not.toHaveBeenCalled();

    await act(async () => {
      useUi.getState().setTaskTrayOpen(true);
    });

    expect(reconcileMock).toHaveBeenCalledTimes(1);
  });
});
