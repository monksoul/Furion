import type { TaskError } from '@/stores/tasks';
import {
  ApiError,
  bareErrorCode,
  describeError,
  errorCodeMessageKey,
  errorMessageKey,
  errorNextStepKey,
} from '@/lib/errors';

/** 生命周期动作 */
export type LifecycleKind = 'enable' | 'disable' | 'reload' | 'uninstall';

/** 生命周期动作名称的翻译键 */
export function lifecycleActionKey(kind: LifecycleKind): 'kindEnable' | 'kindDisable' | 'kindReload' | 'kindUninstall' {
  switch (kind) {
    case 'enable':
      return 'kindEnable';
    case 'disable':
      return 'kindDisable';
    case 'reload':
      return 'kindReload';
    default:
      return 'kindUninstall';
  }
}

/** 该错误是否需要提示“先重启宿主” */
export function restartRequiredForCode(code: string | null): boolean {
  const bare = bareErrorCode(code);
  return (
    bare === 'plugin.activation_quarantined' ||
    bare === 'plugin.reload_pending_restart' ||
    bare === 'plugin.enable_pending_restart'
  );
}

/** 把任意失败转成任务诊断块 */
export function toTaskError(error: unknown): TaskError {
  const description = describeError(error);
  const messageKey =
    error instanceof ApiError ? (errorCodeMessageKey(error.code) ?? errorMessageKey(error)) : 'errors.unknown.message';
  return {
    status: description.status,
    code: description.code,
    traceId: description.traceId,
    message: description.message,
    messageKey,
    nextStepKey: errorNextStepKey(error),
  };
}
