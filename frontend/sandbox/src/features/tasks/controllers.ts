import { useTasks } from '@/stores/tasks';

/** 可中止任务的中止控制器 */
const controllers = new Map<string, AbortController>();

/** 登记一条任务的中止控制器 */
export function registerTaskController(taskId: string): AbortController {
  const controller = new AbortController();
  controllers.set(taskId, controller);
  return controller;
}

/** 释放任务的中止控制器 */
export function releaseTaskController(taskId: string): void {
  controllers.delete(taskId);
}

/** 中止运行中的上传任务 */
export function cancelTask(taskId: string): void {
  const controller = controllers.get(taskId);
  if (controller === undefined) return;
  controller.abort();
  useTasks.getState().patch(taskId, { canCancel: false, stage: 'stage.canceling' });
}
