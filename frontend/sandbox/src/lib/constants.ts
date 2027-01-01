/** 控制台支持的语言 */
export const LOCALES = ['zh-CN', 'en'] as const;

/** 自动刷新间隔 */
export const AUTO_REFRESH_MS = 3000;

/** 控制台语言标识 */
export type AppLocale = (typeof LOCALES)[number];

/** 控制台默认语言 */
export const DEFAULT_LOCALE: AppLocale = 'zh-CN';

/** 判断任意字符串是否为受支持的语言 */
export function isAppLocale(value: string | null | undefined): value is AppLocale {
  return value !== null && value !== undefined && (LOCALES as readonly string[]).includes(value);
}

/** 与首屏主题脚本共享的偏好键 */
export const PREFERENCE_KEYS = {
  theme: 'furion.sandbox.theme',
  locale: 'furion.sandbox.locale',
  rail: 'furion.sandbox.rail',
  density: 'furion.sandbox.density',
  recentCommands: 'furion.sandbox.recent-commands',
} as const;

/** 会话相关键 */
export const SESSION_KEYS = {
  refreshToken: 'furion.sandbox.refresh',
  refreshTokenExpiresAt: 'furion.sandbox.refresh-expires-at',
  provider: 'furion.sandbox.provider',
  /** 跳转前写入、登录页读取并清除的一次性提示 */
  flash: 'furion.sandbox.flash',
  /** 升级视图当前任务的恢复指针 */
  upgradeTask: 'furion.sandbox.upgrade-task',
} as const;

/** 一次性提示的取值 */
export type FlashMessage = 'auth.revokeFailed' | 'auth.passwordChanged' | 'auth.sessionExpired' | 'auth.setupComplete';

/** 判断会话存储里的一次性提示是否为已知取值 */
export function isFlashMessage(value: string | null | undefined): value is FlashMessage {
  return (
    value === 'auth.revokeFailed' ||
    value === 'auth.passwordChanged' ||
    value === 'auth.sessionExpired' ||
    value === 'auth.setupComplete'
  );
}

/** 观测事件采集开关的配置键 */
export const EVENT_CAPTURE_KEY = 'Furion:Observability:EventCaptureEnabled';

/** 口令最大长度 */
export const MAX_PASSWORD_LENGTH = 128;

/** 插件配置文档最大字符数 */
export const MAX_PLUGIN_CONFIGURATION_LENGTH = 64 * 1024;

/** 插件配置文档最大嵌套层级 */
export const MAX_PLUGIN_CONFIGURATION_DEPTH = 32;

/** 前端脚本注入项最大条数 */
export const MAX_FRONTEND_SCRIPTS = 32;

/** 单条前端脚本标题最大字符数 */
export const MAX_FRONTEND_SCRIPT_TITLE_LENGTH = 128;

/** 单条前端脚本内容最大字符数 */
export const MAX_FRONTEND_SCRIPT_CONTENT_LENGTH = 16 * 1024;

/** 前端脚本内容合计最大字符数 */
export const MAX_FRONTEND_SCRIPTS_TOTAL_LENGTH = 64 * 1024;

/** 产品文档地址 */
export const DOCS_URL = 'https://furion.net';

/** 插件市场地址 */
export const MARKETPLACE_URL = 'https://fpkg.net';

/** Sandbox 账户端点暴露的能力名 */
export { CAPABILITY_KEYS, type Capability } from '@/lib/authz';

/** 工作区标识 */
export const WORKSPACES = ['overview', 'plugins', 'runtime', 'observe', 'apps', 'access', 'account', 'about'] as const;

/** 工作区标识 */
export type Workspace = (typeof WORKSPACES)[number];

/** 管理控制台插件自身的标识 */
export const SANDBOX_PLUGIN_ID = 'furion-sandbox';

/** 用户名最小长度 */
export const MIN_USERNAME_LENGTH = 3;

/** 用户名最大长度 */
export const MAX_USERNAME_LENGTH = 32;

/** 用户名字符规则 */
export const USERNAME_PATTERN = /^[a-zA-Z][a-zA-Z0-9._-]*$/;
