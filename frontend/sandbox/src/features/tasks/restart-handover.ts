import type { TaskError } from '@/stores/tasks';

/** 重启交接状态 */
export type RestartHandover = 'committed' | 'not-committed' | 'unknown';

/** 重启稳定码 */
export type RestartCode = 'host.restart_in_progress' | 'host.restart_handover_committed' | 'host.restart_failed';

/** 已知重启稳定码 */
const RESTART_CODES: readonly RestartCode[] = [
  'host.restart_in_progress',
  'host.restart_handover_committed',
  'host.restart_failed',
];

/** 读取重启响应体的交接状态 */
export function readHandover(value: unknown): RestartHandover {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) return 'unknown';
  const handover = (value as Record<string, unknown>).handoverCommitted;
  if (handover === true) return 'committed';
  if (handover === false) return 'not-committed';
  return 'unknown';
}

/** 读取重启错误体的交接状态 */
export function readHandoverFromError(error: { payload: unknown }): RestartHandover {
  return readHandover(error.payload);
}

/** 读取重启稳定码 */
export function readRestartCode(value: unknown): RestartCode | null {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) return null;
  const code = (value as Record<string, unknown>).code;
  return typeof code === 'string' && (RESTART_CODES as readonly string[]).includes(code) ? (code as RestartCode) : null;
}

/** 读取重启错误体的稳定码 */
export function readRestartCodeFromError(error: { payload: unknown; code: string | null }): RestartCode | null {
  return readRestartCode(error.payload) ?? readRestartCode({ code: error.code });
}

/** 已受理阶段的交接提示 */
export function acceptedRestartNotice(handover: RestartHandover, code: RestartCode | null = null): TaskError {
  if (code === 'host.restart_in_progress') {
    return {
      status: null,
      code: 'console.restart_in_progress',
      traceId: null,
      message: 'A restart is already in progress; wait for /health and do not submit another restart.',
      messageKey: 'task.restartInProgress',
      nextStepKey: 'task.restartInProgressNext',
    };
  }
  if (code === 'host.restart_handover_committed' || handover === 'committed') {
    return {
      status: null,
      code: 'console.restart_handover_committed',
      traceId: null,
      message: 'Handover committed; waiting for /health to confirm recovery. Do not restart again.',
      messageKey: 'task.restartHandoverCommitted',
      nextStepKey: 'task.restartHandoverCommittedNext',
    };
  }
  if (handover === 'not-committed') {
    return {
      status: null,
      code: 'console.restart_accepted',
      traceId: null,
      message: 'Restart accepted; waiting for /health to confirm recovery. Do not restart again immediately.',
      messageKey: 'task.restartAcceptedWaiting',
      nextStepKey: 'task.restartAcceptedWaitingNext',
    };
  }
  return {
    status: null,
    code: 'console.restart_handover_unknown',
    traceId: null,
    message: 'The restart handover state is unknown; use /health before restarting again.',
    messageKey: 'task.restartHandoverUnknown',
    nextStepKey: 'task.restartHandoverUnknownNext',
  };
}

/** 等待恢复超时的交接提示 */
export function restartTimeoutNotice(handover: RestartHandover): TaskError {
  if (handover === 'committed') {
    return {
      status: null,
      code: 'console.restart_handover_timeout',
      traceId: null,
      message: 'Handover committed, but /health did not recover before the deadline. Do not restart again.',
      messageKey: 'task.restartHandoverTimeout',
      nextStepKey: 'task.restartHandoverTimeoutNext',
    };
  }
  return {
    status: null,
    code: 'console.restart_timeout',
    traceId: null,
    message: 'The host did not answer health checks before the deadline.',
    messageKey: 'task.restartTimeout',
    nextStepKey: handover === 'unknown' ? 'task.restartHandoverUnknownNext' : 'task.restartTimeoutNext',
  };
}

/** 等待结果时会话失效的交接提示 */
export function restartAuthLostNotice(handover: RestartHandover): TaskError {
  if (handover === 'committed') {
    return {
      status: null,
      code: 'console.restart_handover_auth_lost',
      traceId: null,
      message: 'Handover committed, but the session expired before recovery could be verified.',
      messageKey: 'task.restartHandoverAuthLost',
      nextStepKey: 'task.restartHandoverAuthLostNext',
    };
  }
  return {
    status: null,
    code: 'console.restart_unverified',
    traceId: null,
    message: 'The session expired before the restart result could be verified.',
    messageKey: 'task.restartAuthLost',
    nextStepKey: 'task.restartAuthLostNext',
  };
}

/** 缺少 health.view 时的交接文案键 */
export function restartNoHealthMessageKey(handover: RestartHandover): string {
  if (handover === 'committed') return 'task.restartHandoverCommittedNoHealth';
  if (handover === 'not-committed') return 'task.restartAcceptedNoHealth';
  return 'task.restartNoHealth';
}
