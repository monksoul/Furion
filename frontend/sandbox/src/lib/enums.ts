import type { PluginSlot, PluginState } from '@/lib/api/schemas';

/**
 * 后端枚举 → 翻译键的纯映射。
 *
 * 后端枚举都以 `Unknown = 0` 开头（旧数据/未识别）；映射表必须覆盖 unknown，
 * 未知取值一律落到统一的「未知」条目，禁止把英文原名直接渲染给用户。
 */

/** 插件运行状态（`plugins` 命名空间）。 */
export const PLUGIN_STATE_KEYS: Record<PluginState, string> = {
  unknown: 'unknown',
  installed: 'installed',
  enabled: 'enabled',
  disabled: 'disabled',
  failed: 'failed'
};

/** 插件挂载槽位（`plugins` 命名空间）。 */
export const PLUGIN_SLOT_KEYS: Record<PluginSlot, string> = {
  unknown: 'unknown',
  plugin: 'slotPlugin',
  admin: 'slotAdmin',
  root: 'slotRoot',
  fixed: 'slotFixed'
};

/** 发现记录的登记状态（`observe` 命名空间）。 */
export const DISCOVERY_STATUS_KEYS: Record<string, string> = {
  unknown: 'discoveryStatusUnknown',
  active: 'discoveryStatusActive',
  superseded: 'discoveryStatusSuperseded',
  failed: 'discoveryStatusFailed'
};

/** 发现记录的声明方式（`observe` 命名空间）。 */
export const DISCOVERY_DECLARATION_KEYS: Record<string, string> = {
  unknown: 'declarationUnknown',
  attribute: 'declarationAttribute',
  interface: 'declarationInterface',
  manifest: 'declarationManifest',
  native: 'declarationNative'
};

/** 卸载残留状态（`plugins.attention` 命名空间）。 */
export const RESIDUE_STATUS_KEYS: Record<string, string> = {
  unknown: 'statusUnknown',
  clean: 'statusClean',
  'restart-pending': 'statusRestartPending',
  'leak-suspected': 'statusLeakSuspected',
  'no-load-context': 'statusNoLoadContext',
  'stale-backup': 'staleBackup'
};

/** 待重启原因（`plugins.attention` 命名空间）。 */
export const RESTART_REASON_KEYS: Record<string, string> = {
  unknown: 'reasonUnknown',
  unload: 'reasonUnload',
  disable: 'reasonDisable',
  upgrade: 'reasonUpgrade',
  contract: 'reasonContract'
};

/** 保留身份拒绝原因（`task` 命名空间）。 */
export const IDENTITY_REASON_KEYS: Record<string, string> = {
  unknown: 'identityReasonUnknown',
  reservedPrefix: 'identityReasonReservedPrefix',
  reservedMountSlot: 'identityReasonReservedMountSlot'
};

/** 在映射表中查键，未知取值回退到 `unknown` 项。 */
export function enumMessageKey(table: Record<string, string>, value: string): string {
  const key = table[value];
  if (key !== undefined) return key;
  return table.unknown ?? 'unknown';
}

/** 插件状态翻译键。 */
export function pluginStateKey(state: string): string {
  return enumMessageKey(PLUGIN_STATE_KEYS, state);
}

/** 挂载槽位翻译键。 */
export function pluginSlotKey(slot: string): string {
  return enumMessageKey(PLUGIN_SLOT_KEYS, slot);
}

/** 发现状态翻译键。 */
export function discoveryStatusKey(status: string): string {
  return enumMessageKey(DISCOVERY_STATUS_KEYS, status);
}

/** 发现声明方式翻译键。 */
export function discoveryDeclarationKey(kind: string): string {
  return enumMessageKey(DISCOVERY_DECLARATION_KEYS, kind);
}

/** 残留状态翻译键。 */
export function residueStatusKey(status: string): string {
  return enumMessageKey(RESIDUE_STATUS_KEYS, status);
}

/** 待重启原因翻译键。 */
export function restartReasonKey(reason: string): string {
  return enumMessageKey(RESTART_REASON_KEYS, reason);
}

/** 保留身份拒绝原因翻译键。 */
export function identityReasonKey(reason: string): string {
  return enumMessageKey(IDENTITY_REASON_KEYS, reason);
}
