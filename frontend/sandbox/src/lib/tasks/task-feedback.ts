import type { TaskError } from '@/stores/tasks';
import {
  ApiError,
  bareErrorCode,
  describeError,
  errorCodeMessageKey,
  errorMessageKey,
  errorNextStepKey
} from '@/lib/errors';

/** 生命周期动作（可带确认参数的四类）。 */
export type LifecycleKind = 'enable' | 'disable' | 'reload' | 'uninstall';

/** 生命周期动作名称的翻译键，用于失败 Toast 的“哪个任务”。 */
export function lifecycleActionKey(kind: LifecycleKind): 'kindEnable' | 'kindDisable' | 'kindReload' | 'kindUninstall' {
  switch (kind) {
    case 'enable': return 'kindEnable';
    case 'disable': return 'kindDisable';
    case 'reload': return 'kindReload';
    default: return 'kindUninstall';
  }
}

/**
 * 该错误是否值得提示“需要先重启宿主”。
 *
 * 隔离态与待重启码重试不会消失，任务托盘与页内面板都应给出直达重启入口。
 */
export function restartRequiredForCode(code: string | null): boolean {
  const bare = bareErrorCode(code);
  return bare === 'plugin.activation_quarantined'
    || bare === 'plugin.reload_pending_restart'
    || bare === 'plugin.enable_pending_restart';
}

/**
 * 把任意失败归一化为任务诊断块。
 *
 * 统一在这里产出主文案键与下一步键，任务托盘、页内面板与 Toast 共用同一份口径。
 */
export function toTaskError(error: unknown): TaskError {
  const description = describeError(error);
  const messageKey = error instanceof ApiError
    ? (errorCodeMessageKey(error.code) ?? errorMessageKey(error))
    : 'errors.unknown.message';
  return {
    status: description.status,
    code: description.code,
    traceId: description.traceId,
    message: description.message,
    messageKey,
    nextStepKey: errorNextStepKey(error)
  };
}
