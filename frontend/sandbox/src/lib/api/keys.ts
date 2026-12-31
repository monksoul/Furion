import { withQuery } from '@/lib/query';

/** 稳定的 SWR 键。敏感值或用户输入必须先编码 */
export const apiKeys = {
  bootstrap: '/frontend',
  providers: '/auth/providers',
  /** 首次初始化状态 */
  setupStatus: (providerId: string) => encodeURIComponent(providerId) + '/setup/status',
  /** 首次初始化提交 */
  setupInitialize: (providerId: string) => encodeURIComponent(providerId) + '/setup/initialize',
  plugins: '/plugins',
  /** 带界面语言的插件列表 */
  pluginsFor: (culture: string | null) => withQuery('/plugins', { culture }),
  plugin: (id: string) => '/plugins/' + encodeURIComponent(id),
  /** 带界面语言的插件详情 */
  pluginFor: (id: string, culture: string | null) => withQuery('/plugins/' + encodeURIComponent(id), { culture }),
  pluginHealth: (id: string) => '/plugins/' + encodeURIComponent(id) + '/health',
  /** 进程型插件运行信息 */
  pluginProcess: (id: string) => '/plugins/' + encodeURIComponent(id) + '/process',
  /** 插件清单文件 */
  pluginManifest: (id: string) => '/plugins/' + encodeURIComponent(id) + '/manifest',
  /** 插件配置节文档 */
  pluginConfiguration: (id: string) => '/plugins/' + encodeURIComponent(id) + '/configuration',
  pendingRestarts: '/plugins/pending-restarts',
  pendingCleanup: '/plugins/pending-cleanup',
  cleanupDeadLetters: '/plugins/cleanup-dead-letters',
  residue: '/plugins/residue',
  trustedAuthors: '/plugins/trusted-authors',
  /** 插件包源清单 */
  feedSources: '/plugins/sources',
  /** 插件包源搜索结果 */
  feedSearch: (q: string, sourceId: string | null) =>
    withQuery('/plugins/sources/search', { q: q.length > 0 ? q : null, sourceId }),
  /** 审计记录 */
  audits: (limit: number) => withQuery('/plugins/audits', { limit }),
  hostHealth: '/health',
  pluginHealthList: '/health/plugins',
  hostMonitor: '/host/monitor',
  /** 模块装配快照 */
  composition: '/host/composition',
  metrics: '/observability/metrics',
  events: (plugin: string | null, level: string | null, eventType: string | null, page: number) =>
    withQuery('/observability/events', { pluginId: plugin, level, eventType, page: page > 1 ? page : null }),
  logs: (level: string | null, search: string | null, page: number) =>
    withQuery('/observability/logs', { level, search, page: page > 1 ? page : null }),
  discovery: (plugin: string | null) => withQuery('/observability/discovery', { pluginId: plugin }),
  watchdog: (plugin: string | null, limit: number) => withQuery('/observability/watchdog', { pluginId: plugin, limit }),
  settings: '/settings',
  /** 应用工作区设置 */
  appSettings: '/apps/settings',
  /** 前端脚本注入配置 */
  frontendScripts: '/frontend/scripts',
  /** 按节读取配置 */
  settingsFor: (section: string | null) => withQuery('/settings', { section }),
  /** 访问管理面状态 */
  accessStatus: '/access',
  /** 权限目录 */
  accessPermissions: '/access/permissions',
  /** 用户列表 */
  accessUsers: '/access/users',
  /** 用户角色 */
  accessUserRoles: (id: string) => '/access/users/' + encodeURIComponent(id) + '/roles',
  /** 角色列表 */
  accessRoles: '/access/roles',
  /** 角色权限 */
  accessRolePermissions: (id: string) => '/access/roles/' + encodeURIComponent(id) + '/permissions',
} as const;
