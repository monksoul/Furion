import type { Capabilities } from '@/lib/api/schemas';

/**
 * 插件动作可用性
 *
 * 列表行内菜单、详情页动作条与详情页 URL 动作共用同一套判定，规则只维护一处。
 * 判定只回答「界面是否允许发起」，最终授权与状态校验仍由服务端裁决。
 */

/** 可在界面上发起的插件生命周期动作。 */
export type PluginActionKind = 'enable' | 'disable' | 'reload' | 'upgrade' | 'uninstall';

/** 动作不可用的原因。 */
export type PluginActionReason = 'permission' | 'developer' | 'system-trust' | 'busy' | 'state';

/**
 * 动作在界面上的呈现方式。
 *
 * available 可点击；disabled 需要显示禁用项与原因；hidden 表示没有权限，直接不渲染。
 */
export type PluginActionStatus = 'available' | 'disabled' | 'hidden';

/** 单个动作的判定结果。 */
export interface PluginActionState {
  /** 呈现方式。 */
  status: PluginActionStatus;
  /** 不可用原因；可用时为空。 */
  reason: PluginActionReason | null;
}

/** 判定动作所需的插件信息、权限与运行态。 */
export interface PluginActionContext {
  /** 插件状态：unknown/installed/enabled/disabled/failed。 */
  state: string;
  /** 插件来源：installed/developer。 */
  source: string;
  /** 是否为系统插件。 */
  system: boolean;
  /** 当前账号的插件动作能力；会话未就绪时为空，按全部无权限处理。 */
  capabilities: PluginActionCapabilities | null;
  /** 该插件是否已有进行中的任务；进行中不再重复发起。 */
  isBusy?: boolean;
}

/** 判定需要的权限子集，其余能力与插件动作无关。 */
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

/** 全部动作的判定结果。 */
export type PluginActionMatrix = Record<PluginActionKind, PluginActionState>;

/** 动作枚举，顺序即菜单与检查的固定顺序。 */
export const PLUGIN_ACTIONS: readonly PluginActionKind[] = ['enable', 'disable', 'reload', 'upgrade', 'uninstall'];

/** 动作对应的权限能力字段。 */
const CAPABILITY_OF: Record<PluginActionKind, keyof PluginActionCapabilities> = {
  enable: 'pluginsEnable',
  disable: 'pluginsDisable',
  reload: 'pluginsReload',
  upgrade: 'pluginsUpgrade',
  uninstall: 'pluginsUninstall'
};

/** 各动作允许的插件状态；未列出的动作要求插件处于任意已安装状态。 */
const ALLOWED_STATES: Partial<Record<PluginActionKind, readonly string[]>> = {
  enable: ['installed', 'disabled', 'failed'],
  disable: ['enabled'],
  reload: ['enabled', 'failed']
};

/** 系统插件必须先取得信任权限才能执行的动作。 */
const SYSTEM_TRUST_GUARDED: readonly PluginActionKind[] = ['disable', 'reload', 'uninstall'];

/** 动作不可用原因的文案键（`plugins` 命名空间）。 */
const REASON_KEYS: Record<PluginActionReason, string> = {
  permission: 'pluginActionReasonPermission',
  developer: 'pluginActionReasonDeveloper',
  'system-trust': 'pluginActionReasonSystemTrust',
  busy: 'pluginActionReasonBusy',
  state: 'pluginActionReasonState'
};

/**
 * 插件是否处于已安装（可管理）状态。
 *
 * 后端生命周期动作只对已安装记录生效；unknown 表示宿主未识别，不能发起管理动作。
 *
 * @param state 插件状态
 * @returns 可管理时为真
 */
export function isInstalledState(state: string): boolean {
  return state === 'installed' || state === 'enabled' || state === 'disabled' || state === 'failed';
}

/**
 * 判定单个动作的可用性。
 *
 * @param action 动作
 * @param context 判定输入
 * @param developer 是否开发模式直载
 * @param canTrustSystem 是否持有系统插件信任权限
 * @returns 动作判定结果
 */
function resolveOne(
  action: PluginActionKind,
  context: PluginActionContext,
  developer: boolean,
  canTrustSystem: boolean
): PluginActionState {
  // 没有权限时隐藏而不是禁用：禁用后仍可点会被误当成“可以试一下”。
  if (context.capabilities?.[CAPABILITY_OF[action]] !== true) {
    return { status: 'hidden', reason: 'permission' };
  }
  // 开发模式直载插件由宿主目录控制，后端拒绝全部生命周期动作。
  if (developer) return { status: 'disabled', reason: 'developer' };
  if (context.system && SYSTEM_TRUST_GUARDED.includes(action) && !canTrustSystem) {
    return { status: 'disabled', reason: 'system-trust' };
  }
  if (context.isBusy === true) return { status: 'disabled', reason: 'busy' };
  const allowed = ALLOWED_STATES[action];
  const stateAllowed = allowed !== undefined ? allowed.includes(context.state) : isInstalledState(context.state);
  if (!stateAllowed) return { status: 'disabled', reason: 'state' };
  return { status: 'available', reason: null };
}

/**
 * 判定全部生命周期动作的可用性。
 *
 * @param context 插件信息、权限与运行态
 * @returns 每个动作的判定结果
 */
export function resolvePluginActions(context: PluginActionContext): PluginActionMatrix {
  const developer = context.source === 'developer';
  const canTrustSystem = context.capabilities?.pluginsTrust === true || context.capabilities?.pluginsManage === true;
  const matrix = {} as PluginActionMatrix;
  for (const action of PLUGIN_ACTIONS) {
    matrix[action] = resolveOne(action, context, developer, canTrustSystem);
  }
  return matrix;
}

/**
 * 详情页头部的唯一主操作。
 *
 * 启用与禁用互斥，只返回当前状态与权限下可用的那一个。
 *
 * @param matrix 动作判定结果
 * @returns 主操作；两个都不可用时为空
 */
export function primaryPluginAction(matrix: PluginActionMatrix): 'enable' | 'disable' | null {
  if (matrix.enable.status === 'available') return 'enable';
  if (matrix.disable.status === 'available') return 'disable';
  return null;
}

/**
 * 动作是否需要先确认再提交。
 *
 * 禁用、重载与卸载会中断正在运行的插件或删除文件，统一走确认框。
 *
 * @param action 动作
 * @returns 需要确认时为真
 */
export function isDestructiveAction(action: PluginActionKind): action is 'disable' | 'reload' | 'uninstall' {
  return action === 'disable' || action === 'reload' || action === 'uninstall';
}

/** 动作名称的文案键（`plugins` 命名空间）。 */
export function pluginActionLabelKey(action: PluginActionKind): string {
  switch (action) {
    case 'enable': return 'actions.enable';
    case 'disable': return 'actions.disable';
    case 'reload': return 'actions.reload';
    case 'upgrade': return 'actions.upgrade';
    default: return 'actions.uninstall';
  }
}

/**
 * 动作不可用原因的文案键。
 *
 * @param reason 不可用原因
 * @returns `plugins` 命名空间下的文案键
 */
export function pluginActionReasonKey(reason: PluginActionReason): string {
  return REASON_KEYS[reason];
}
