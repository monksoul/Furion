import { apiRequest } from '@/lib/api/client';
import { HostHealthSchema } from '@/lib/api/schemas';
import { ApiError } from '@/lib/errors';

/** 重启恢复轮询的总时限，6 分钟 */
const RESTART_DEADLINE_MS = 6 * 60 * 1000;
/** 重启后每两次健康检查的间隔 */
const RESTART_INTERVAL_MS = 2000;
/** 重启后第一次健康检查前的等待时间 */
const RESTART_FIRST_DELAY_MS = 1500;
/** 单次健康检查的等待上限，30 秒 */
const RESTART_HEALTH_TIMEOUT_MS = 30_000;

/** 重启恢复轮询的观察结果 */
export interface RestartProbe {
  /** 最后读到的宿主健康状态 */
  lastStatus: string | null;
  /** 最后读到的宿主实例标识 */
  instanceId: string | null;
  /** 最后读到的宿主启动时间 */
  startedAtUtc: string | null;
  /** 轮询期间是否观察到健康检查不可用 */
  sawOutage: boolean;
  /** 轮询是否因会话失效而提前结束 */
  authLost: boolean;
}

/** 宿主实例身份 */
export interface HostInstance {
  /** 宿主实例标识 */
  instanceId: string | null;
  /** 宿主启动时间 */
  startedAtUtc: string | null;
}

/** 读取一次宿主实例身份 */
export async function readCurrentHostInstance(signal: AbortSignal): Promise<HostInstance | null> {
  try {
    const raw = await apiRequest<unknown>('health', { signal, timeoutMs: RESTART_HEALTH_TIMEOUT_MS });
    const parsed = HostHealthSchema.safeParse(raw);
    if (!parsed.success) return null;
    return { instanceId: parsed.data.instanceId ?? null, startedAtUtc: parsed.data.startedAtUtc ?? null };
  } catch (error) {
    if (error instanceof ApiError && error.kind === 'aborted') throw error;
    return null;
  }
}

/** 构造中止错误 */
function abortedError(): ApiError {
  return new ApiError({ status: 0, code: 'console.aborted', message: 'Aborted', kind: 'aborted' });
}

/** 可中止的延时 */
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

/** 等待页面重新可见 */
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

/** 重启后轮询宿主健康 */
export async function probeRestartHealth(signal: AbortSignal): Promise<RestartProbe> {
  let lastStatus: string | null = null;
  let instanceId: string | null = null;
  let startedAtUtc: string | null = null;
  const startedAt = Date.now();
  let attempts = 0;
  let sawOutage = false;
  let authLost = false;
  while (Date.now() - startedAt < RESTART_DEADLINE_MS) {
    await waitUntilVisible(signal);
    const delayBeforeCheck = attempts === 0 ? RESTART_FIRST_DELAY_MS : RESTART_INTERVAL_MS;
    const remainingBeforeDelay = RESTART_DEADLINE_MS - (Date.now() - startedAt);
    if (remainingBeforeDelay <= 0) break;
    await delay(Math.min(delayBeforeCheck, remainingBeforeDelay), signal);
    await waitUntilVisible(signal);
    const remainingBeforeCheck = RESTART_DEADLINE_MS - (Date.now() - startedAt);
    if (remainingBeforeCheck <= 0) break;
    attempts += 1;
    try {
      const raw = await apiRequest<unknown>('health', {
        signal,
        timeoutMs: Math.min(RESTART_HEALTH_TIMEOUT_MS, remainingBeforeCheck),
      });
      const parsed = HostHealthSchema.safeParse(raw);
      if (parsed.success) {
        lastStatus = parsed.data.status;
        instanceId = parsed.data.instanceId ?? null;
        startedAtUtc = parsed.data.startedAtUtc ?? null;
        break;
      }
    } catch (error) {
      if (error instanceof ApiError && error.kind === 'aborted') throw error;
      if (error instanceof ApiError && error.status === 401) {
        authLost = true;
        break;
      }
      sawOutage = true;
    }
  }
  return { lastStatus, instanceId, startedAtUtc, sawOutage, authLost };
}
