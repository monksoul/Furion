import type { FurionAuthContext, FurionHostBridge } from '@furion/plugin-sdk';
import type { AppWindowBounds } from '@/stores/app-windows';
import { getAccessToken, getAccessTokenExpiresAt } from '@/lib/auth/session';
import type { Account } from '@/lib/api/schemas';

/** 单个窗口的 iframe 与上下文桥 */
export interface WindowEntry {
  /** 窗口 iframe */
  iframe: HTMLIFrameElement | null;
  /** 应用地址 */
  url: string;
  /** 是否同源 */
  sameOrigin: boolean;
  /** 上下文桥 */
  bridge: FurionHostBridge | null;
  /** 标题栏图标对象地址，关闭窗口时释放 */
  iconObjectUrl: string | null;
  /** 标题栏自定动作插槽，供 React 菜单 portal 挂载 */
  headerActions: HTMLElement | null;
  /** 加载遮罩容器，供 React 加载态 portal 挂载 */
  loadingOverlay: HTMLElement | null;
  /** 内置 React 内容容器 */
  contentHost: HTMLElement | null;
}

/** 由会话构造插件认证上下文 */
export function toAuthContext(account: Account | null): FurionAuthContext | null {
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
export function isSameOrigin(url: string): boolean {
  try {
    return new URL(url, window.location.origin).origin === window.location.origin;
  } catch {
    return false;
  }
}

/** 从事件负载中读取窗口标识 */
export function readWindowId(state: unknown): string | null {
  const id = (state as { id?: unknown } | null)?.id;
  return typeof id === 'string' ? id : null;
}

/** 从事件负载中读取窗口几何信息 */
export function readWindowBounds(state: unknown): AppWindowBounds | null {
  const value = state as { x?: unknown; y?: unknown; width?: unknown; height?: unknown } | null;
  if (value === null || value === undefined) return null;
  const { x, y, width, height } = value;
  if (
    typeof x !== 'number' ||
    typeof y !== 'number' ||
    typeof width !== 'number' ||
    typeof height !== 'number' ||
    !Number.isFinite(x) ||
    !Number.isFinite(y) ||
    !Number.isFinite(width) ||
    !Number.isFinite(height)
  ) {
    return null;
  }
  return { x, y, width, height };
}
