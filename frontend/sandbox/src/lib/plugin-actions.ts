import type { Capabilities } from '@/lib/api/schemas';

/** 可在界面上发起的插件生命周期动作 */
export type PluginActionKind = 'enable' | 'disable' | 'reload' | 'upgrade' | 'uninstall';

/** 动作不可用的 `reason` 取值 */
export type PluginActionReason =
  'permission' | 'developer' | 'system-trust' | 'busy' | 'state' | 'dependents' | 'pending-restart';

/** 动作在界面上的显示方式 */
export type PluginActionStatus = 'available' | 'disabled' | 'hidden';

/** 单个动作的结果 */
export interface PluginActionState {
  /** 显示方式 */
  status: PluginActionStatus;
  /** 不可用的 `reason` */
  reason: PluginActionReason | null;
}

/** 动作判定需要的插件信息、权限与运行态 */
export interface PluginActionContext {
  /** 插件状态 */
  state: string;
  /** 插件来源 */
  source: string;
  /** 是否为系统插件 */
  system: boolean;
  /** 当前账号的插件动作能力 */
  capabilities: PluginActionCapabilities | null;
  /** 该插件是否有进行中的任务 */
  isBusy?: boolean;
  /** 依赖当前插件的插件标识 */
  dependents?: readonly string[];
  /** 当前插件是否登记了待重启 */
  pendingRestart?: boolean;
}

/** 判定需要的权限子集 */
export type PluginActionCapabilities = Pick<
  Capabilities,
  | 'pluginsEnable'
  | 'pluginsDisable'
  | 'pluginsReload'
  | 'pluginsUpgrade'
  | 'pluginsUninstall'
  | 'pluginsTrust'
  | 'pluginsManage'
>;

/** 全部动作的判定结果 */
export type PluginActionMatrix = Record<PluginActionKind, PluginActionState>;

/** 动作列表 */
export const PLUGIN_ACTIONS: readonly PluginActionKind[] = ['enable', 'disable', 'reload', 'upgrade', 'uninstall'];

/** 动作对应的权限能力字段 */
const CAPABILITY_OF: Record<PluginActionKind, keyof PluginActionCapabilities> = {
  enable: 'pluginsEnable',
  disable: 'pluginsDisable',
  reload: 'pluginsReload',
  upgrade: 'pluginsUpgrade',
  uninstall: 'pluginsUninstall',
};

/** 各动作允许的插件状态 */
const ALLOWED_STATES: Partial<Record<PluginActionKind, readonly string[]>> = {
  enable: ['installed', 'disabled', 'failed'],
  disable: ['enabled', 'failed'],
  reload: ['enabled'],
};

/** 系统插件需要信任权限的动作 */
const SYSTEM_TRUST_GUARDED: readonly PluginActionKind[] = ['disable', 'reload', 'upgrade', 'uninstall'];

/** `reason` 的文案键（`plugins` 命名空间） */
const REASON_KEYS: Record<PluginActionReason, string> = {
  permission: 'pluginActionReasonPermission',
  developer: 'pluginActionReasonDeveloper',
  'system-trust': 'pluginActionReasonSystemTrust',
  busy: 'pluginActionReasonBusy',
  state: 'pluginActionReasonState',
  dependents: 'pluginActionReasonDependents',
  'pending-restart': 'pluginActionReasonPendingRestart',
};

/** 插件是否处于已安装状态 */
export function isInstalledState(state: string): boolean {
  return state === 'installed' || state === 'enabled' || state === 'disabled' || state === 'failed';
}

/** 判定单个动作的可用性 */
function resolveOne(
  action: PluginActionKind,
  context: PluginActionContext,
  developer: boolean,
  canTrustSystem: boolean,
): PluginActionState {
  if (context.capabilities?.[CAPABILITY_OF[action]] !== true) {
    return { status: 'hidden', reason: 'permission' };
  }
  if (developer) return { status: 'disabled', reason: 'developer' };
  if (context.system && SYSTEM_TRUST_GUARDED.includes(action) && !canTrustSystem) {
    return { status: 'disabled', reason: 'system-trust' };
  }
  if (context.isBusy === true) return { status: 'disabled', reason: 'busy' };
  const allowed = ALLOWED_STATES[action];
  const stateAllowed =
    allowed !== undefined
      ? allowed.includes(context.state)
      : isInstalledState(context.state) || context.state === 'unknown';
  if (!stateAllowed) return { status: 'disabled', reason: 'state' };
  if (context.pendingRestart === true && (action === 'enable' || action === 'reload')) {
    return { status: 'disabled', reason: 'pending-restart' };
  }
  if (action === 'reload' && (context.dependents?.length ?? 0) > 0) {
    return { status: 'disabled', reason: 'dependents' };
  }
  return { status: 'available', reason: null };
}

/** 判定全部生命周期动作的可用性 */
export function resolvePluginActions(context: PluginActionContext): PluginActionMatrix {
  const developer = context.source === 'developer';
  const canTrustSystem = context.capabilities?.pluginsTrust === true || context.capabilities?.pluginsManage === true;
  const matrix = {} as PluginActionMatrix;
  for (const action of PLUGIN_ACTIONS) {
    matrix[action] = resolveOne(action, context, developer, canTrustSystem);
  }
  return matrix;
}

/** 详情页头部的主操作 */
export function primaryPluginAction(matrix: PluginActionMatrix): 'enable' | 'disable' | null {
  if (matrix.enable.status === 'available') return 'enable';
  if (matrix.disable.status === 'available') return 'disable';
  return null;
}

/** 动作是否需要确认 */
export function isDestructiveAction(action: PluginActionKind): action is 'disable' | 'reload' | 'uninstall' {
  return action === 'disable' || action === 'reload' || action === 'uninstall';
}

/** 动作名称的文案键（`plugins` 命名空间） */
export function pluginActionLabelKey(action: PluginActionKind): string {
  switch (action) {
    case 'enable':
      return 'actions.enable';
    case 'disable':
      return 'actions.disable';
    case 'reload':
      return 'actions.reload';
    case 'upgrade':
      return 'actions.upgrade';
    default:
      return 'actions.uninstall';
  }
}

/** 动作不可用码的文案键 */
export function pluginActionReasonKey(reason: PluginActionReason): string {
  return REASON_KEYS[reason];
}
