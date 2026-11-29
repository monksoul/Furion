import { apiRequest } from '@/lib/api/client';
import { HostHealthSchema } from '@/lib/api/schemas';
import { ApiError } from '@/lib/errors';

/** 重启后最多检查几次健康状态。 */
const MAX_RESTART_ATTEMPTS = 30;
/** 重启后每两次健康检查的间隔。 */
const RESTART_INTERVAL_MS = 2000;
/** 重启后第一次健康检查前的等待时间。 */
const RESTART_FIRST_DELAY_MS = 1500;

/** 重启恢复轮询的观察结果。 */
export interface RestartProbe {
  /** 最后读到的宿主健康状态；始终未读到时为 null。 */
  lastStatus: string | null;
  /** 轮询期间是否观察到健康检查不可用。 */
  sawOutage: boolean;
  /** 轮询是否因会话失效而提前结束。 */
  authLost: boolean;
}

/** 构造中止错误。 */
function abortedError(): ApiError {
  return new ApiError({ status: 0, code: 'console.aborted', message: 'Aborted', kind: 'aborted' });
}

/**
 * 可中止的延时。
 *
 * @param milliseconds 延时毫秒数
 * @param signal 中止信号
 * @returns 延时结束
 * @throws {ApiError} 延时期间收到中止信号
 */
function delay(milliseconds: number, signal: AbortSignal): Promise<void> {
  return new Promise((resolve, reject) => {
    if (signal.aborted) {
      reject(abortedError());
      return;
    }
    const timeout = window.setTimeout(() => {
      signal.removeEventListener('abort', onAbort);
      resolve();
    }, milliseconds);
    const onAbort = (): void => {
      window.clearTimeout(timeout);
      reject(abortedError());
    };
    signal.addEventListener('abort', onAbort, { once: true });
  });
}

/**
 * 等待页面重新可见。
 *
 * @param signal 中止信号
 * @returns 页面可见时完成
 * @throws {ApiError} 等待期间收到中止信号
 */
function waitUntilVisible(signal: AbortSignal): Promise<void> {
  if (typeof document === 'undefined' || !document.hidden) return Promise.resolve();
  if (signal.aborted) return Promise.reject(abortedError());
  return new Promise((resolve, reject) => {
    const cleanup = (): void => {
      document.removeEventListener('visibilitychange', onVisible);
      signal.removeEventListener('abort', onStop);
    };
    const onVisible = (): void => {
      if (document.hidden) return;
      cleanup();
      resolve();
    };
    const onStop = (): void => {
      cleanup();
      reject(abortedError());
    };
    document.addEventListener('visibilitychange', onVisible);
    signal.addEventListener('abort', onStop, { once: true });
  });
}

/**
 * 重启后轮询宿主健康，直到读到状态、会话失效或用尽次数。
 *
 * 页面隐藏时暂停请求，恢复可见后继续检查；取消时由中止信号结束。
 * 读到过一次健康检查不可用，才算观察到宿主进入过重启过程。
 *
 * @param signal 中止信号
 * @returns 轮询观察结果
 * @throws {ApiError} 轮询被取消
 */
export async function probeRestartHealth(signal: AbortSignal): Promise<RestartProbe> {
  let lastStatus: string | null = null;
  let attempts = 0;
  let sawOutage = false;
  let authLost = false;
  while (attempts < MAX_RESTART_ATTEMPTS) {
    await waitUntilVisible(signal);
    await delay(attempts === 0 ? RESTART_FIRST_DELAY_MS : RESTART_INTERVAL_MS, signal);
    await waitUntilVisible(signal);
    attempts += 1;
    try {
      const raw = await apiRequest<unknown>('health', { signal, timeoutMs: 5000 });
      const parsed = HostHealthSchema.safeParse(raw);
      if (parsed.success) {
        lastStatus = parsed.data.status;
        break;
      }
    } catch (error) {
      if (error instanceof ApiError && error.kind === 'aborted') throw error;
      // 会话在重启窗口内失效时无法继续核对，只能如实给出未确认结论。
      if (error instanceof ApiError && error.status === 401) {
        authLost = true;
        break;
      }
      sawOutage = true;
    }
  }
  return { lastStatus, sawOutage, authLost };
}
