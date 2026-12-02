'use client';

import { useMemo } from 'react';
import { useHostRestart } from '@/features/tasks/use-host-restart';
import { useLifecycleTask } from '@/features/tasks/use-lifecycle-task';
import { usePackageTask } from '@/features/tasks/use-package-task';
import { useTaskNotifications } from '@/features/tasks/use-task-notifications';

export { cancelTask } from '@/features/tasks/controllers';

/**
 * 任务动作
 *
 * 由安装/升级、生命周期与受管重启三个 hook 组合；依赖不变时返回值引用稳定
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
