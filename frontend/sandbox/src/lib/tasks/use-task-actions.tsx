'use client';

import { useMemo } from 'react';
import { useHostRestart } from '@/features/tasks/use-host-restart';
import { useLifecycleTask } from '@/features/tasks/use-lifecycle-task';
import { usePackageTask } from '@/features/tasks/use-package-task';
import { useTaskNotifications } from '@/features/tasks/use-task-notifications';

export { cancelTask } from '@/features/tasks/controllers';

/**
 * 命令面板、页面与任务托盘共享的任务动作。
 *
 * 由安装/升级、生命周期与受管重启三个 hook 组合而成；
 * 返回对象在依赖不变时保持引用稳定。
 *
 * @returns 安装、升级、生命周期与重启动作
 */
export function useTaskActions() {
  const notifications = useTaskNotifications();
  const packageTask = usePackageTask(notifications);
  const lifecycleTask = useLifecycleTask(notifications);
  const hostRestart = useHostRestart(notifications);

  return useMemo(
    () => ({ ...packageTask, ...lifecycleTask, ...hostRestart }),
    [packageTask, lifecycleTask, hostRestart]
  );
}
