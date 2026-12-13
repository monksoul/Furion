'use client';

import { useEffect, useRef, type RefObject } from 'react';
import {
  createHostBridge,
  type FurionAuthContext,
  type FurionHostBridge,
  type FurionHostContext,
  type FurionThemeMode,
} from '@furion/plugin-sdk';
import type { Account } from '@/lib/api/schemas';
import { getAccessToken, getAccessTokenExpiresAt, renewAccessToken } from '@/lib/auth/session';
import { useSession } from '@/stores/session';

/** 应用上下文桥参数 */
export interface UseAppContextBridgeOptions {
  /** 插件 iframe 引用 */
  iframeRef: RefObject<HTMLIFrameElement | null>;
  /** 插件应用地址 */
  appUrl: string | null;
  /** 当前语言 */
  locale: string;
  /** 当前主题 */
  theme: FurionThemeMode;
}

/** 构造认证上下文 */
function toAuthContext(account: Account | null): FurionAuthContext | null {
  const token = getAccessToken();
  if (token === null || account === null) return null;
  return {
    accessToken: token,
    expiresAt: new Date(getAccessTokenExpiresAt()).toISOString(),
    user: {
      username: account.user.username ?? '',
      displayName: account.user.displayName ?? account.user.username ?? '',
      roles: [...account.user.roles],
    },
  };
}

/** 判断应用地址是否同源 */
function isSameOrigin(appUrl: string | null): boolean {
  if (appUrl === null) return false;
  try {
    return new URL(appUrl, window.location.origin).origin === window.location.origin;
  } catch {
    return false;
  }
}

/** 给同源插件 iframe 提供宿主上下文 */
export function useAppContextBridge({ iframeRef, appUrl, locale, theme }: UseAppContextBridgeOptions): void {
  const status = useSession((state) => state.status);
  const account = useSession((state) => state.account);
  const bridgeRef = useRef<FurionHostBridge | null>(null);
  const stateRef = useRef({ status, account, locale, theme });
  stateRef.current = { status, account, locale, theme };

  useEffect(() => {
    if (!isSameOrigin(appUrl)) return undefined;
    const bridge = createHostBridge({
      targetWindow: () => iframeRef.current?.contentWindow ?? null,
      getContext: (): FurionHostContext | null => {
        const current = stateRef.current;
        if (current.status !== 'authenticated') return null;
        return {
          auth: toAuthContext(current.account),
          locale: current.locale,
          theme: current.theme,
        };
      },
      refreshAuth: async () => {
        const outcome = await renewAccessToken(true);
        if (outcome !== 'renewed') return null;
        return toAuthContext(stateRef.current.account);
      },
    });
    bridgeRef.current = bridge;
    bridge.publish();
    return () => {
      bridgeRef.current = null;
      bridge.dispose();
    };
  }, [appUrl, iframeRef]);

  useEffect(() => {
    bridgeRef.current?.publish();
  }, [account, locale, status, theme]);

  useEffect(() => {
    if (status === 'authenticated') return;
    bridgeRef.current?.expire('rejected');
  }, [status]);
}
