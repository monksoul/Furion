import {
  PLUGIN_CONTEXT_CHANNEL,
  PLUGIN_CONTEXT_VERSION,
  isPluginContextRequest,
  type PluginContextResponse,
} from './protocol';
import type { FurionAuthContext, FurionHostBridge, FurionHostBridgeOptions, FurionHostContext } from './types.js';

/** 创建宿主桥 */
export function createHostBridge(options: FurionHostBridgeOptions): FurionHostBridge {
  const win = options.window ?? getDefaultWindow();
  if (win === undefined) throw new Error('The Furion host bridge requires a browser window.');
  const origin = win.location.origin;
  const timeoutMs = options.timeoutMs ?? 3000;
  let disposed = false;

  const target = (): Window | null => options.targetWindow();

  const post = (message: PluginContextResponse, currentTarget = target()): void => {
    if (currentTarget === null || disposed) return;
    currentTarget.postMessage(message, origin);
  };

  const sendExpired = (
    reason: 'not-authenticated' | 'rejected' | 'unavailable',
    requestId?: string,
  ): void => {
    post({
      channel: PLUGIN_CONTEXT_CHANNEL,
      version: PLUGIN_CONTEXT_VERSION,
      action: 'expired',
      requestId,
      reason,
    });
  };

  const readContext = (): FurionHostContext | null => {
    try {
      return options.getContext();
    } catch (error) {
      options.onError?.(error instanceof Error ? error : new Error(String(error)));
      return null;
    }
  };

  const ensureContext = async (): Promise<FurionHostContext | null> => {
    let context = readContext();
    if (context === null) return null;
    if (context.auth !== null) return context;
    if (options.refreshAuth === undefined) return context;
    const auth = await withTimeout(options.refreshAuth(), timeoutMs);
    if (auth === null) return null;
    context = { ...context, auth };
    return context;
  };

  const refreshContext = async (): Promise<FurionHostContext | null> => {
    const context = readContext();
    if (context === null || options.refreshAuth === undefined) return null;
    const auth = await withTimeout(options.refreshAuth(), timeoutMs);
    return auth === null ? null : { ...context, auth };
  };

  const publish = (): void => {
    const context = readContext();
    if (context === null) {
      sendExpired('unavailable');
      return;
    }
    post({
      channel: PLUGIN_CONTEXT_CHANNEL,
      version: PLUGIN_CONTEXT_VERSION,
      action: 'context',
      context,
    });
  };

  const handleMessage = async (event: MessageEvent): Promise<void> => {
    if (disposed) return;
    if (event.origin !== origin) return;
    if (event.source !== target()) return;
    if (!isPluginContextRequest(event.data)) return;
    const request = event.data;
    try {
      const context = request.action === 'refresh' ? await refreshContext() : await ensureContext();
      if (context === null) {
        sendExpired('rejected', request.action === 'refresh' ? request.requestId : undefined);
        return;
      }
      post(
        {
          channel: PLUGIN_CONTEXT_CHANNEL,
          version: PLUGIN_CONTEXT_VERSION,
          action: 'context',
          requestId: request.action === 'refresh' ? request.requestId : undefined,
          context,
        },
        event.source as Window,
      );
    } catch (error) {
      options.onError?.(error instanceof Error ? error : new Error(String(error)));
      sendExpired('unavailable', request.action === 'refresh' ? request.requestId : undefined);
    }
  };

  const listener = (event: MessageEvent): void => {
    void handleMessage(event);
  };

  win.addEventListener('message', listener);

  return {
    publish,
    expire: (reason = 'rejected') => sendExpired(reason),
    isConnected: () => target() !== null,
    dispose: () => {
      disposed = true;
      win.removeEventListener('message', listener);
    },
  };
}

/** 读取默认窗口 */
function getDefaultWindow(): Window | undefined {
  return typeof window === 'undefined' ? undefined : window;
}

/** 限时等待续期 */
function withTimeout<T>(task: Promise<T>, timeoutMs: number): Promise<T> {
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error('The host auth refresh timed out.')), timeoutMs);
    task.then(
      (value) => {
        clearTimeout(timer);
        resolve(value);
      },
      (error: unknown) => {
        clearTimeout(timer);
        reject(error instanceof Error ? error : new Error(String(error)));
      },
    );
  });
}

/** 认证上下文别名 */
export type { FurionAuthContext };
