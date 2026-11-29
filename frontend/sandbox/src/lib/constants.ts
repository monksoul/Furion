/** 控制台支持的语言，按菜单顺序排列。 */
export const LOCALES = ['zh-CN', 'en'] as const;

/** 控制台语言标识。 */
export type AppLocale = (typeof LOCALES)[number];

/** 控制台默认语言。 */
export const DEFAULT_LOCALE: AppLocale = 'zh-CN';

/** 判断任意字符串是否为受支持的语言。 */
export function isAppLocale(value: string | null | undefined): value is AppLocale {
  return value !== null && value !== undefined && (LOCALES as readonly string[]).includes(value);
}

/** 与首屏主题脚本共享的偏好键。 */
export const PREFERENCE_KEYS = {
  theme: 'furion.sandbox.theme',
  locale: 'furion.sandbox.locale',
  rail: 'furion.sandbox.rail',
  density: 'furion.sandbox.density',
  recentCommands: 'furion.sandbox.recent-commands'
} as const;

/**
 * 会话相关键
 *
 * 刷新令牌与签发方式存在本地存储，多个标签页和窗口共用登录会话；
 * 一次性提示只存在会话存储，随标签页关闭失效。
 */
export const SESSION_KEYS = {
  refreshToken: 'furion.sandbox.refresh',
  refreshTokenExpiresAt: 'furion.sandbox.refresh-expires-at',
  provider: 'furion.sandbox.provider',
  /** 跳转前写入、登录页读取并清除的一次性提示。 */
  flash: 'furion.sandbox.flash'
} as const;

/** 一次性提示的取值；只认这两种，其他值忽略。 */
export type FlashMessage = 'auth.revokeFailed' | 'auth.passwordChanged';

/** 判断会话存储里的一次性提示是否为已知取值。 */
export function isFlashMessage(value: string | null | undefined): value is FlashMessage {
  return value === 'auth.revokeFailed' || value === 'auth.passwordChanged';
}

/** 后端冻结的观测事件采集开关配置键。 */
export const EVENT_CAPTURE_KEY = 'Furion:Observability:EventCaptureEnabled';

/** 口令硬上限，与身份插件 `FurionIdentityPasswordPolicy.MaximumLength` 保持一致。 */
export const MAX_PASSWORD_LENGTH = 128;

/** 产品文档地址；打开时带 noopener/noreferrer。 */
export const DOCS_URL = 'https://furion.net';

/**
 * Sandbox 账户端点暴露的能力名
 *
 * 能力与权限码的映射在 {@link '@/lib/authz'}；这里转出以保持既有引用路径。
 */
export { CAPABILITY_KEYS, type Capability } from '@/lib/authz';

/** 工作区标识，也是每个控制台页面的第二段路径。 */
export const WORKSPACES = ['overview', 'plugins', 'runtime', 'observe', 'account', 'about'] as const;

/** 工作区标识。 */
export type Workspace = (typeof WORKSPACES)[number];
