'use client';

import { useAppWindows } from '@/stores/app-windows';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';

/** 清空跨账号持久化的任务队列 */
export function clearSessionTasks(): void {
  useTasks.setState({ tasks: [] });
}

/** 清空会话相关的任务、覆盖层与窗口状态，保留用户偏好 */
export function clearSessionScopedState(): void {
  clearSessionTasks();
  useUi.setState({
    paletteOpen: false,
    shortcutsOpen: false,
    attentionOpen: false,
    taskTrayOpen: false,
    isRefreshingAll: false,
  });
  useAppWindows.getState().closeAll();
}
