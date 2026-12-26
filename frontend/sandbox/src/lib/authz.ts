import type { Capabilities } from '@/lib/api/schemas';

/** 管理控制台权限完整码 */
export const SANDBOX_PERMISSIONS = {
  pluginsView: 'furion-sandbox.plugins.view',
  pluginsInstall: 'furion-sandbox.plugins.install',
  pluginsUpgrade: 'furion-sandbox.plugins.upgrade',
  pluginsEnable: 'furion-sandbox.plugins.enable',
  pluginsDisable: 'furion-sandbox.plugins.disable',
  pluginsReload: 'furion-sandbox.plugins.reload',
  pluginsUninstall: 'furion-sandbox.plugins.uninstall',
  pluginsTrust: 'furion-sandbox.plugins.trust',
  pluginsManage: 'furion-sandbox.plugins.manage',
  healthView: 'furion-sandbox.health.view',
  observabilityView: 'furion-sandbox.observability.view',
  settingsView: 'furion-sandbox.settings.view',
  settingsManage: 'furion-sandbox.settings.manage',
  hostView: 'furion-sandbox.host.view',
  hostRestart: 'furion-sandbox.host.restart',
  hostCollectGarbage: 'furion-sandbox.host.collect-garbage',
  accessView: 'furion-sandbox.access.view',
  accessManage: 'furion-sandbox.access.manage',
  auditsView: 'furion-sandbox.audits.view',
} as const;

/** 控制台动作能力名 */
export type Capability = keyof typeof SANDBOX_PERMISSIONS;

/** 能力名清单 */
export const CAPABILITY_KEYS = Object.keys(SANDBOX_PERMISSIONS) as Capability[];

/** 通配权限码 */
const WILDCARD = '*';

/** 判断已持有权限是否覆盖目标权限 */
export function grantsPermission(granted: readonly string[], required: string): boolean {
  if (granted.includes(WILDCARD) || granted.includes(required)) return true;
  for (let index = required.lastIndexOf('.'); index > 0; index = required.lastIndexOf('.', index - 1)) {
    if (granted.includes(required.slice(0, index) + '.manage')) return true;
  }
  return false;
}

/** 由权限码派生控制台动作能力 */
export function deriveCapabilities(permissions: readonly string[]): Capabilities {
  const capabilities = {} as Capabilities;
  for (const capability of CAPABILITY_KEYS) {
    capabilities[capability] = grantsPermission(permissions, SANDBOX_PERMISSIONS[capability]);
  }
  return capabilities;
}
