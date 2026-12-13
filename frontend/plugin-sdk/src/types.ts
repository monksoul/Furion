/** 主题模式 */
export type FurionThemeMode = 'light' | 'dark' | 'system';

/** 插件上下文中的用户 */
export interface FurionUser {
  /** 用户名 */
  username: string;
  /** 显示名 */
  displayName: string;
  /** 角色 */
  roles: string[];
}

/** 插件上下文中的认证信息 */
export interface FurionAuthContext {
  /** 访问令牌 */
  accessToken: string;
  /** 到期时刻 */
  expiresAt: string;
  /** 用户 */
  user: FurionUser;
}

/** 宿主发给插件的上下文 */
export interface FurionHostContext {
  /** 认证信息 */
  auth: FurionAuthContext | null;
  /** 语言区域 */
  locale: string;
  /** 主题模式 */
  theme: FurionThemeMode;
}

/** 插件侧上下文快照 */
export type FurionPluginSnapshot = FurionHostContext;

/** 插件侧上下文错误码 */
export type FurionPluginContextErrorCode =
  | 'not-browser'
  | 'not-embedded'
  | 'not-authenticated'
  | 'unavailable'
  | 'expired';

/** 插件侧上下文选项 */
export interface FurionPluginContextOptions {
  /** 浏览器窗口 */
  window?: Window;
  /** 握手超时毫秒数 */
  timeoutMs?: number;
}

/** 宿主桥选项 */
export interface FurionHostBridgeOptions {
  /** 浏览器窗口 */
  window?: Window;
  /** 当前 iframe 窗口 */
  targetWindow: () => Window | null;
  /** 读取当前上下文 */
  getContext: () => FurionHostContext | null;
  /** 续期认证 */
  refreshAuth?: () => Promise<FurionAuthContext | null>;
  /** 续期超时毫秒数 */
  timeoutMs?: number;
  /** 错误回调 */
  onError?: (error: Error) => void;
}

/** 插件侧上下文 */
export interface FurionPluginContext {
  /** 是否运行在同源 iframe 中 */
  readonly isEmbedded: boolean;
  /** 读取当前快照 */
  getSnapshot(): FurionPluginSnapshot;
  /** 订阅上下文变化 */
  subscribe(listener: (snapshot: FurionPluginSnapshot) => void): () => void;
  /** 等待首次上下文 */
  ready(): Promise<FurionPluginSnapshot>;
  /** 读取访问令牌 */
  getAccessToken(): Promise<string>;
  /** 强制续期访问令牌 */
  refreshAccessToken(): Promise<string>;
  /** 读取当前用户 */
  getUser(): FurionUser | null;
  /** 读取当前语言 */
  getLocale(): string;
  /** 读取当前主题 */
  getTheme(): FurionThemeMode;
  /** 带认证的 fetch */
  fetchWithAuth(input: RequestInfo | URL, init?: RequestInit): Promise<Response>;
  /** 释放消息监听 */
  dispose(): void;
}

/** 宿主桥 */
export interface FurionHostBridge {
  /** 推送当前上下文 */
  publish(): void;
  /** 广播会话失效 */
  expire(reason?: 'not-authenticated' | 'rejected' | 'unavailable'): void;
  /** 是否已连接 iframe */
  isConnected(): boolean;
  /** 释放消息监听 */
  dispose(): void;
}
