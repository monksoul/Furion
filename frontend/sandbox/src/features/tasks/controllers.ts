import { useTasks } from '@/stores/tasks';

/** 可中止任务的中止控制器；按任务标识存放。 */
const controllers = new Map<string, AbortController>();

/**
 * 登记一条任务的中止控制器。
 *
 * 安装/升级上传与受管重启可真正中止；同一任务重复登记会替换旧控制器。
 *
 * @param taskId 任务标识
 * @returns 本次任务使用的中止控制器
 */
export function registerTaskController(taskId: string): AbortController {
  const controller = new AbortController();
  controllers.set(taskId, controller);
  return controller;
}

/**
 * 释放任务的中止控制器。
 *
 * @param taskId 任务标识
 */
export function releaseTaskController(taskId: string): void {
  controllers.delete(taskId);
}

/**
 * 中止运行中的上传任务。
 *
 * 只有持有 AbortController 的上传任务可以真正中止；
 * 生命周期请求已经发给宿主，取消时只改本地状态。
 *
 * @param taskId 任务标识
 */
export function cancelTask(taskId: string): void {
  const controller = controllers.get(taskId);
  if (controller === undefined) return;
  controller.abort();
  useTasks.getState().patch(taskId, { canCancel: false, stage: 'stage.canceling' });
}
