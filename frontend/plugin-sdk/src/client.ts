import {
  PLUGIN_CONTEXT_CHANNEL,
  PLUGIN_CONTEXT_VERSION,
  isPluginContextResponse,
  type PluginContextResponse,
} from './protocol.js';
import type {
  FurionHostContext,
  FurionPluginContext,
  FurionPluginContextErrorCode,
  FurionPluginContextOptions,
  FurionPluginSnapshot,
  FurionThemeMode,
  FurionUser,
} from './types.js';

/** 插件上下文错误 */
export class FurionPluginContextError extends Error {
  /** 错误码 */
  readonly code: FurionPluginContextErrorCode;

  /** 创建错误 */
  constructor(code: FurionPluginContextErrorCode, message: string) {
    super(message);
    this.name = 'FurionPluginContextError';
    this.code = code;
  }
}

/** 创建插件上下文 */
export function createPluginContext(options: FurionPluginContextOptions = {}): FurionPluginContext {
  const win = options.window ?? getDefaultWindow();
  if (win === undefined) return createDetachedContext();
  const timeoutMs = options.timeoutMs ?? 3000;
  const embedded = isSameOriginParent(win);
  let snapshot = readLocalSnapshot(win);
  let disposed = false;
  let handshake: Promise<FurionPluginSnapshot> | null = null;
  let refreshPromise: Promise<string> | null = null;
  const listeners = new Set<(snapshot: FurionPluginSnapshot) => void>();
  const pending = new Map<
    string,
    {
      resolve: (snapshot: FurionPluginSnapshot) => void;
      reject: (error: Error) => void;
      timer: number;
    }
  >();

  const notify = (): void => {
    for (const listener of listeners) listener(snapshot);
  };

  const settle = (key: string, snapshotValue: FurionPluginSnapshot): void => {
    const entry = pending.get(key);
    if (entry === undefined) return;
    pending.delete(key);
    win.clearTimeout(entry.timer);
    entry.resolve(snapshotValue);
  };

  const reject = (key: string, error: Error): void => {
    const entry = pending.get(key);
    if (entry === undefined) return;
    pending.delete(key);
    win.clearTimeout(entry.timer);
    entry.reject(error);
  };

  const rejectAll = (error: Error): void => {
    for (const key of [...pending.keys()]) reject(key, error);
  };

  const post = (action: 'ready' | 'refresh', requestId?: string): void => {
    if (!embedded) throw new FurionPluginContextError('not-embedded', 'The plugin is not running in the host shell.');
    const message: Record<string, unknown> = {
      channel: PLUGIN_CONTEXT_CHANNEL,
      version: PLUGIN_CONTEXT_VERSION,
      action,
    };
    if (requestId !== undefined) message.requestId = requestId;
    win.parent.postMessage(message, win.location.origin);
  };

  const wait = (key: string, action: 'ready' | 'refresh', requestId?: string): Promise<FurionPluginSnapshot> => {
    if (pending.has(key)) {
      return Promise.reject(new FurionPluginContextError('unavailable', 'A context request is already pending.'));
    }
    return new Promise((resolve, rejectValue) => {
      const timer = win.setTimeout(() => {
        pending.delete(key);
        rejectValue(new FurionPluginContextError('unavailable', 'The host context bridge did not answer.'));
      }, timeoutMs);
      pending.set(key, {
        resolve: (value) => {
          win.clearTimeout(timer);
          resolve(value);
        },
        reject: (error) => {
          win.clearTimeout(timer);
          rejectValue(error);
        },
        timer,
      });
      try {
        post(action, requestId);
      } catch (error) {
        pending.delete(key);
        win.clearTimeout(timer);
        rejectValue(error instanceof Error ? error : new Error(String(error)));
      }
    });
  };

  const applyContext = (context: FurionHostContext): void => {
    snapshot = {
      auth: context.auth,
      locale: context.locale.length > 0 ? context.locale : snapshot.locale,
      theme: context.theme,
    };
    notify();
  };

  const handleMessage = (event: MessageEvent): void => {
    if (disposed) return;
    if (event.source !== win.parent || event.origin !== win.location.origin) return;
    if (!isPluginContextResponse(event.data)) return;
    const message = event.data;
    if (message.action === 'expired') {
      snapshot = { ...snapshot, auth: null };
      notify();
      const error = new FurionPluginContextError(
        message.reason === 'unavailable' ? 'unavailable' : 'expired',
        'The host session is no longer available.',
      );
      if (message.requestId !== undefined) reject(message.requestId, error);
      else rejectAll(error);
      return;
    }

    applyContext(message.context);
    settle(message.requestId ?? 'ready', snapshot);
  };

  if (embedded) win.addEventListener('message', handleMessage);

  const context: FurionPluginContext = {
    isEmbedded: embedded,
    getSnapshot: () => snapshot,
    subscribe: (listener) => {
      listeners.add(listener);
      return () => listeners.delete(listener);
    },
    ready: () => {
      if (!embedded) return Promise.resolve(snapshot);
      if (handshake !== null) return handshake;
      handshake = wait('ready', 'ready').finally(() => {
        handshake = null;
      });
      return handshake;
    },
    getAccessToken: async () => {
      if (snapshot.auth !== null && !isExpiring(snapshot.auth.expiresAt)) return snapshot.auth.accessToken;
      if (handshake === null) await context.ready();
      if (snapshot.auth === null) {
        throw new FurionPluginContextError('not-authenticated', 'The host user is not authenticated.');
      }
      return context.refreshAccessToken();
    },
    refreshAccessToken: async () => {
      if (!embedded) throw new FurionPluginContextError('not-embedded', 'The plugin is not running in the host shell.');
      if (refreshPromise !== null) return refreshPromise;
      const requestId = 'refresh-' + Date.now().toString(36) + '-' + Math.random().toString(36).slice(2);
      refreshPromise = wait(requestId, 'refresh', requestId)
        .then((value) => {
          if (value.auth === null) throw new FurionPluginContextError('not-authenticated', 'The host user is not authenticated.');
          return value.auth.accessToken;
        })
        .finally(() => {
          refreshPromise = null;
        });
      return refreshPromise;
    },
    getUser: () => snapshot.auth?.user ?? null,
    getLocale: () => snapshot.locale,
    getTheme: () => snapshot.theme,
    fetchWithAuth: async (input, init) => {
      const token = await context.getAccessToken();
      const headers = new Headers(init?.headers);
      headers.set('Authorization', 'Bearer ' + token);
      const response = await fetch(input, { ...init, headers });
      if (response.status !== 401) return response;
      const renewed = await context.refreshAccessToken();
      headers.set('Authorization', 'Bearer ' + renewed);
      return fetch(input, { ...init, headers });
    },
    dispose: () => {
      disposed = true;
      if (embedded) win.removeEventListener('message', handleMessage);
      rejectAll(new FurionPluginContextError('unavailable', 'The plugin context was disposed.'));
    },
  };

  return context;
}

/** 创建无宿主上下文 */
function createDetachedContext(): FurionPluginContext {
  const snapshot: FurionPluginSnapshot = { auth: null, locale: 'en', theme: 'system' };
  const error = new FurionPluginContextError('not-browser', 'The plugin context requires a browser window.');
  const reject = (): Promise<never> => Promise.reject(error);
  return {
    isEmbedded: false,
    getSnapshot: () => snapshot,
    subscribe: () => () => undefined,
    ready: () => Promise.resolve(snapshot),
    getAccessToken: reject,
    refreshAccessToken: reject,
    getUser: () => null,
    getLocale: () => snapshot.locale,
    getTheme: () => snapshot.theme,
    fetchWithAuth: async () => reject(),
    dispose: () => undefined,
  };
}

/** 读取本地快照 */
function readLocalSnapshot(win: Window): FurionPluginSnapshot {
  const declaredTheme = win.document.documentElement.dataset.theme;
  const theme: FurionThemeMode = declaredTheme === 'light' || declaredTheme === 'dark' ? declaredTheme : 'system';
  return {
    auth: null,
    locale: win.document.documentElement.lang || win.navigator.language || 'en',
    theme,
  };
}

/** 判断父窗口是否同源 */
function isSameOriginParent(win: Window): boolean {
  try {
    return win.parent !== win && win.parent.location.origin === win.location.origin;
  } catch {
    return false;
  }
}

/** 判断令牌是否将过期 */
function isExpiring(expiresAt: string): boolean {
  const value = Date.parse(expiresAt);
  return !Number.isFinite(value) || value - Date.now() < 30_000;
}

/** 读取默认窗口 */
function getDefaultWindow(): Window | undefined {
  return typeof window === 'undefined' ? undefined : window;
}

/** 重新导出响应类型 */
export type { PluginContextResponse };
/** 重新导出用户类型 */
export type { FurionUser };
