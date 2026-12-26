import { describe, expect, it } from 'vitest';
import {
  isDestructiveAction,
  isInstalledState,
  PLUGIN_ACTIONS,
  pluginActionLabelKey,
  pluginActionReasonKey,
  primaryPluginAction,
  resolvePluginActions,
  type PluginActionCapabilities,
  type PluginActionContext,
  type PluginActionKind,
} from '@/lib/plugin-actions';

const ALL_CAPABILITIES: PluginActionCapabilities = {
  pluginsEnable: true,
  pluginsDisable: true,
  pluginsReload: true,
  pluginsUpgrade: true,
  pluginsUninstall: true,
  pluginsTrust: false,
  pluginsManage: false,
};

function context(overrides: Partial<PluginActionContext> = {}): PluginActionContext {
  return {
    state: 'enabled',
    source: 'installed',
    system: false,
    capabilities: ALL_CAPABILITIES,
    isBusy: false,
    ...overrides,
  };
}

function actionOf(overrides: Partial<PluginActionContext>, action: PluginActionKind) {
  return resolvePluginActions(context(overrides))[action];
}

describe('插件动作可用性矩阵', () => {
  it('运行中的普通插件：禁用、重载、升级、卸载可用，启用仅在非运行状态可用', () => {
    const matrix = resolvePluginActions(context());
    expect(matrix.disable).toEqual({ status: 'available', reason: null });
    expect(matrix.reload).toEqual({ status: 'available', reason: null });
    expect(matrix.upgrade).toEqual({ status: 'available', reason: null });
    expect(matrix.uninstall).toEqual({ status: 'available', reason: null });
    expect(matrix.enable).toEqual({ status: 'disabled', reason: 'state' });
    expect(primaryPluginAction(matrix)).toBe('disable');
  });

  it.each([
    ['installed', 'enable', 'available', { disable: 'disabled', reload: 'disabled' }],
    ['disabled', 'enable', 'available', { disable: 'disabled', reload: 'disabled' }],
    ['failed', 'enable', 'available', { disable: 'available', reload: 'disabled' }],
  ] as const)('%s 状态的动作约束', (state, action, expected, others) => {
    const matrix = resolvePluginActions(context({ state }));
    expect(matrix[action]).toEqual({ status: expected, reason: null });
    expect(primaryPluginAction(matrix)).toBe('enable');
    for (const [other, status] of Object.entries(others)) {
      expect(matrix[other as PluginActionKind].status).toBe(status);
    }
    expect(matrix.upgrade.status).toBe('available');
    expect(matrix.uninstall.status).toBe('available');
  });

  it('未识别状态仍可升级与卸载，其余动作禁用', () => {
    const matrix = resolvePluginActions(context({ state: 'unknown' }));
    expect(matrix.upgrade).toEqual({ status: 'available', reason: null });
    expect(matrix.uninstall).toEqual({ status: 'available', reason: null });
    expect(matrix.enable).toEqual({ status: 'disabled', reason: 'state' });
    expect(matrix.disable).toEqual({ status: 'disabled', reason: 'state' });
    expect(matrix.reload).toEqual({ status: 'disabled', reason: 'state' });
    expect(primaryPluginAction(matrix)).toBeNull();
  });

  it('开发模式直载插件全部动作显示为禁用并给出原因', () => {
    const matrix = resolvePluginActions(context({ source: 'developer', state: 'installed' }));
    for (const action of PLUGIN_ACTIONS) {
      expect(matrix[action]).toEqual({ status: 'disabled', reason: 'developer' });
    }
    expect(primaryPluginAction(matrix)).toBeNull();
  });

  it('系统插件没有信任权限时禁用、重载、升级与卸载都显示为禁用，启用仍按状态判定', () => {
    const matrix = resolvePluginActions(context({ system: true, state: 'disabled' }));
    expect(matrix.disable).toEqual({ status: 'disabled', reason: 'system-trust' });
    expect(matrix.reload).toEqual({ status: 'disabled', reason: 'system-trust' });
    expect(matrix.uninstall).toEqual({ status: 'disabled', reason: 'system-trust' });
    expect(matrix.upgrade).toEqual({ status: 'disabled', reason: 'system-trust' });
    expect(matrix.enable.status).toBe('available');
    expect(primaryPluginAction(matrix)).toBe('enable');
  });

  it('系统插件持有信任或管理权限后受守卫的动作恢复可用', () => {
    expect(
      actionOf({ system: true, capabilities: { ...ALL_CAPABILITIES, pluginsTrust: true } }, 'disable').status,
    ).toBe('available');
    expect(
      actionOf({ system: true, capabilities: { ...ALL_CAPABILITIES, pluginsTrust: true } }, 'upgrade').status,
    ).toBe('available');
    expect(
      actionOf({ system: true, capabilities: { ...ALL_CAPABILITIES, pluginsManage: true } }, 'uninstall').status,
    ).toBe('available');
  });

  it('缺少权限的动作直接隐藏而不是禁用', () => {
    const matrix = resolvePluginActions(
      context({
        state: 'enabled',
        capabilities: { ...ALL_CAPABILITIES, pluginsDisable: false, pluginsUpgrade: false },
      }),
    );
    expect(matrix.disable).toEqual({ status: 'hidden', reason: 'permission' });
    expect(matrix.upgrade).toEqual({ status: 'hidden', reason: 'permission' });
    expect(matrix.reload.status).toBe('available');
  });

  it('能力未就绪时全部动作隐藏', () => {
    const matrix = resolvePluginActions(context({ capabilities: null }));
    for (const action of PLUGIN_ACTIONS) {
      expect(matrix[action]).toEqual({ status: 'hidden', reason: 'permission' });
    }
    expect(primaryPluginAction(matrix)).toBeNull();
  });

  it('该插件已有进行中的任务时剩余动作全部禁用', () => {
    const matrix = resolvePluginActions(context({ state: 'enabled', isBusy: true }));
    for (const action of PLUGIN_ACTIONS) {
      expect(matrix[action]).toEqual({ status: 'disabled', reason: 'busy' });
    }
  });

  it('存在依赖者时只禁用重载并给出被依赖原因', () => {
    const matrix = resolvePluginActions(context({ state: 'enabled', dependents: ['consumer'] }));
    expect(matrix.reload).toEqual({ status: 'disabled', reason: 'dependents' });
    expect(matrix.disable).toEqual({ status: 'available', reason: null });
    expect(matrix.uninstall).toEqual({ status: 'available', reason: null });
    expect(matrix.upgrade).toEqual({ status: 'available', reason: null });
  });

  it('待重启时禁用启用与重载，其余动作仍按后端状态判定', () => {
    const running = resolvePluginActions(context({ state: 'enabled', pendingRestart: true }));
    expect(running.reload).toEqual({ status: 'disabled', reason: 'pending-restart' });
    expect(running.enable).toEqual({ status: 'disabled', reason: 'state' });
    expect(running.disable).toEqual({ status: 'available', reason: null });
    expect(running.upgrade).toEqual({ status: 'available', reason: null });
    expect(running.uninstall).toEqual({ status: 'available', reason: null });

    const stopped = resolvePluginActions(context({ state: 'disabled', pendingRestart: true }));
    expect(stopped.enable).toEqual({ status: 'disabled', reason: 'pending-restart' });
    expect(stopped.reload).toEqual({ status: 'disabled', reason: 'state' });
  });
});

describe('插件动作辅助函数', () => {
  it('只有已安装状态可以管理', () => {
    expect(isInstalledState('installed')).toBe(true);
    expect(isInstalledState('enabled')).toBe(true);
    expect(isInstalledState('disabled')).toBe(true);
    expect(isInstalledState('failed')).toBe(true);
    expect(isInstalledState('unknown')).toBe(false);
  });

  it('禁用、重载与卸载需要确认，启用与升级直接执行或导航', () => {
    expect(isDestructiveAction('disable')).toBe(true);
    expect(isDestructiveAction('reload')).toBe(true);
    expect(isDestructiveAction('uninstall')).toBe(true);
    expect(isDestructiveAction('enable')).toBe(false);
    expect(isDestructiveAction('upgrade')).toBe(false);
  });

  it('动作名称与原因都映射到 plugins 命名空间下的固定文案键', () => {
    expect(pluginActionLabelKey('enable')).toBe('actions.enable');
    expect(pluginActionLabelKey('uninstall')).toBe('actions.uninstall');
    expect(pluginActionReasonKey('developer')).toBe('pluginActionReasonDeveloper');
    expect(pluginActionReasonKey('system-trust')).toBe('pluginActionReasonSystemTrust');
    expect(pluginActionReasonKey('state')).toBe('pluginActionReasonState');
    expect(pluginActionReasonKey('dependents')).toBe('pluginActionReasonDependents');
    expect(pluginActionReasonKey('pending-restart')).toBe('pluginActionReasonPendingRestart');
  });
});
