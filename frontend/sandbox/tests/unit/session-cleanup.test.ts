import { describe, expect, it } from 'vitest';
import { clearSessionScopedState, clearSessionTasks } from '@/lib/auth/session-cleanup';
import type { PluginApp } from '@/lib/apps';
import { buildTaskRecord } from '@/features/tasks/task-updates';
import { useAppWindows } from '@/stores/app-windows';
import { usePreferences } from '@/stores/preferences';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';

const APP: PluginApp = {
  pluginId: 'demo',
  name: 'Demo',
  version: '1.0.0',
  iconUrl: null,
  installedAtUtc: null,
  description: null,
  url: '/furion/demo/',
};

describe('会话级状态清理', () => {
  it('启动阶段清任务时保留应用窗口与覆盖层，不覆盖已保存的窗口几何', () => {
    useTasks.setState({
      tasks: [
        buildTaskRecord({
          kind: 'install',
          targetId: null,
          targetLabel: 'demo',
          status: 'success',
          stage: 'stage.completed',
        }),
      ],
    });
    useUi.setState({ attentionOpen: true });
    useAppWindows.setState({ windows: [APP], activePluginId: APP.pluginId });

    clearSessionTasks();

    expect(useTasks.getState().tasks).toEqual([]);
    expect(useUi.getState().attentionOpen).toBe(true);
    expect(useAppWindows.getState().windows).toEqual([APP]);
    expect(useAppWindows.getState().activePluginId).toBe(APP.pluginId);

    useUi.setState({ attentionOpen: false });
    useAppWindows.getState().closeAll();
  });

  it('清空任务、覆盖层与打开的应用窗口，保留用户偏好', () => {
    useTasks.setState({
      tasks: [
        buildTaskRecord({
          kind: 'install',
          targetId: null,
          targetLabel: 'demo',
          status: 'success',
          stage: 'stage.completed',
        }),
      ],
    });
    useUi.setState({ paletteOpen: false, attentionOpen: true, taskTrayOpen: true });
    useAppWindows.setState({
      windows: [APP],
      activePluginId: APP.pluginId,
      minimizedPluginIds: [APP.pluginId],
    });
    usePreferences.setState({ theme: 'dark', appsView: 'compact', railCollapsed: true });

    clearSessionScopedState();

    expect(useTasks.getState().tasks).toEqual([]);
    expect(useUi.getState()).toMatchObject({
      paletteOpen: false,
      shortcutsOpen: false,
      attentionOpen: false,
      taskTrayOpen: false,
      isRefreshingAll: false,
    });
    expect(useAppWindows.getState().windows).toEqual([]);
    expect(useAppWindows.getState().activePluginId).toBeNull();
    expect(useAppWindows.getState().minimizedPluginIds).toEqual([]);
    expect(usePreferences.getState()).toMatchObject({ theme: 'dark', appsView: 'compact', railCollapsed: true });
  });
});
