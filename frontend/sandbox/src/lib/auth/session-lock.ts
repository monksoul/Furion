import { readStorage, writeStorage } from '@/lib/auth/session-storage';

/** 跨标签页串行化刷新令牌轮换的 Web Locks 名称。 */
const REFRESH_LOCK_NAME = 'furion-session-refresh';

/** 浏览器不支持 Web Locks 时的本地存储锁键。 */
const FALLBACK_LOCK_KEY = 'furion.sandbox.refresh-lock';

/** 本地存储锁的租约时长。 */
const FALLBACK_LOCK_TTL_MS = 5_000;

/** 本地存储锁的轮询间隔与最长等待。 */
const FALLBACK_LOCK_POLL_MS = 50;
const FALLBACK_LOCK_WAIT_MS = 5_000;

interface FallbackLockState {
  /** 持锁标签页标识。 */
  owner: string;
  /** 租约到期时刻。 */
  expiresAt: number;
}

function readFallbackLock(): FallbackLockState | null {
  const raw = readStorage(FALLBACK_LOCK_KEY);
  if (raw === null) return null;
  try {
    const parsed = JSON.parse(raw) as Partial<FallbackLockState>;
    if (typeof parsed.owner !== 'string' || typeof parsed.expiresAt !== 'number') return null;
    return { owner: parsed.owner, expiresAt: parsed.expiresAt };
  } catch {
    return null;
  }
}

function acquireFallbackLock(owner: string): boolean {
  const current = readFallbackLock();
  if (current !== null && current.owner !== owner && current.expiresAt > Date.now()) return false;
  writeStorage(FALLBACK_LOCK_KEY, JSON.stringify({ owner, expiresAt: Date.now() + FALLBACK_LOCK_TTL_MS }));
  return readFallbackLock()?.owner === owner;
}

function releaseFallbackLock(owner: string): void {
  if (readFallbackLock()?.owner === owner) writeStorage(FALLBACK_LOCK_KEY, null);
}

function waitForLockPoll(): Promise<void> {
  return new Promise((resolve) => {
    window.setTimeout(resolve, FALLBACK_LOCK_POLL_MS);
  });
}

async function withFallbackLock<T>(task: () => Promise<T>): Promise<T> {
  const owner = Date.now().toString(36) + Math.random().toString(36).slice(2);
  const deadline = Date.now() + FALLBACK_LOCK_WAIT_MS;
  while (!acquireFallbackLock(owner)) {
    if (Date.now() >= deadline) return task();
    await waitForLockPoll();
  }
  try {
    return await task();
  } finally {
    releaseFallbackLock(owner);
  }
}

/**
 * 串行化刷新令牌轮换
 *
 * 同一浏览器的多个标签页会同时启动并各自刷新；刷新令牌一次性轮换，
 * 并发刷新会让后到的标签页收到 401 并清掉共用会话，表现为来回跳登录页。
 * 支持 Web Locks 时用它跨标签页排队，否则退化为带租约的本地存储锁。
 *
 * @param task 需要独占执行的刷新动作
 * @returns 刷新动作的结果
 */
export function withRefreshLock<T>(task: () => Promise<T>): Promise<T> {
  const locks = typeof navigator === 'undefined'
    ? undefined
    : (navigator as Navigator & { locks?: { request<TLock>(name: string, callback: () => Promise<TLock>): Promise<TLock> } }).locks;
  if (locks !== undefined) return locks.request(REFRESH_LOCK_NAME, task);
  return withFallbackLock(task);
}
