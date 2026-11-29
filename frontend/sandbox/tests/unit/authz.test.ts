import { describe, expect, it } from 'vitest';
import { CAPABILITY_KEYS, SANDBOX_PERMISSIONS, deriveCapabilities, grantsPermission } from '@/lib/authz';

describe('权限匹配', () => {
  it('精确码、通配与上级 manage 都放行', () => {
    expect(grantsPermission(['furion-sandbox.plugins.view'], 'furion-sandbox.plugins.view')).toBe(true);
    expect(grantsPermission(['*'], 'furion-sandbox.settings.manage')).toBe(true);
    expect(grantsPermission(['furion-sandbox.plugins.manage'], 'furion-sandbox.plugins.install')).toBe(true);
    expect(grantsPermission(['furion-sandbox.plugins.manage'], 'furion-sandbox.plugins.uninstall')).toBe(true);
  });

  it('上级 manage 不跨分组放行', () => {
    expect(grantsPermission(['furion-sandbox.plugins.manage'], 'furion-sandbox.health.view')).toBe(false);
    expect(grantsPermission(['furion-sandbox.plugins.manage'], 'furion-sandbox.host.restart')).toBe(false);
    expect(grantsPermission(['furion-sandbox.settings.manage'], 'furion-sandbox.settings.view')).toBe(true);
    expect(grantsPermission(['furion-sandbox.settings.manage'], 'furion-sandbox.plugins.view')).toBe(false);
  });

  it('未授予的权限保持关闭', () => {
    expect(grantsPermission([], 'furion-sandbox.plugins.view')).toBe(false);
    expect(grantsPermission(['furion-sandbox.plugins.view'], 'furion-sandbox.plugins.install')).toBe(false);
  });
});

describe('能力派生', () => {
  it('能力名与权限码一一对应', () => {
    expect(CAPABILITY_KEYS).toHaveLength(Object.keys(SANDBOX_PERMISSIONS).length);
    expect(new Set(CAPABILITY_KEYS).size).toBe(CAPABILITY_KEYS.length);
    for (const capability of CAPABILITY_KEYS) {
      expect(SANDBOX_PERMISSIONS[capability].startsWith('furion-sandbox.')).toBe(true);
    }
  });

  it('细粒度权限只放行对应动作', () => {
    const capabilities = deriveCapabilities(['furion-sandbox.plugins.install']);
    expect(capabilities.pluginsInstall).toBe(true);
    expect(capabilities.pluginsUpgrade).toBe(false);
    expect(capabilities.pluginsManage).toBe(false);
    expect(capabilities.pluginsView).toBe(false);
  });

  it('plugins.manage 覆盖全部插件动作但不覆盖其他分组', () => {
    const capabilities = deriveCapabilities(['furion-sandbox.plugins.manage']);
    expect(capabilities.pluginsView).toBe(true);
    expect(capabilities.pluginsInstall).toBe(true);
    expect(capabilities.pluginsUpgrade).toBe(true);
    expect(capabilities.pluginsEnable).toBe(true);
    expect(capabilities.pluginsDisable).toBe(true);
    expect(capabilities.pluginsReload).toBe(true);
    expect(capabilities.pluginsUninstall).toBe(true);
    expect(capabilities.pluginsTrust).toBe(true);
    expect(capabilities.healthView).toBe(false);
    expect(capabilities.observabilityView).toBe(false);
    expect(capabilities.settingsView).toBe(false);
    expect(capabilities.hostRestart).toBe(false);
  });
});
