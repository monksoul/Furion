import type { PluginSlot, PluginState, PluginTrustStatus } from '@/lib/api/schemas';

/** 后端枚举到翻译键的映射 */

/** 插件运行状态（`plugins` 命名空间） */
export const PLUGIN_STATE_KEYS: Record<PluginState, string> = {
  unknown: 'unknown',
  installed: 'installed',
  enabled: 'enabled',
  disabled: 'disabled',
  failed: 'failed',
};

/** 插件挂载槽位（`plugins` 命名空间） */
export const PLUGIN_SLOT_KEYS: Record<PluginSlot, string> = {
  unknown: 'unknown',
  plugin: 'slotPlugin',
  admin: 'slotAdmin',
  root: 'slotRoot',
  fixed: 'slotFixed',
};

/** 作者信任状态（`plugins` 命名空间） */
export const PLUGIN_TRUST_KEYS: Record<PluginTrustStatus, string> = {
  unknown: 'trustStatusUnknown',
  unsigned: 'trustStatusUnsigned',
  trusted: 'trustStatusTrusted',
  untrusted: 'trustStatusUntrusted',
};

/** 发现记录的登记状态（`observe` 命名空间） */
export const DISCOVERY_STATUS_KEYS: Record<string, string> = {
  unknown: 'discoveryStatusUnknown',
  active: 'discoveryStatusActive',
  superseded: 'discoveryStatusSuperseded',
  failed: 'discoveryStatusFailed',
};

/** 发现记录的声明方式（`observe` 命名空间） */
export const DISCOVERY_DECLARATION_KEYS: Record<string, string> = {
  unknown: 'declarationUnknown',
  attribute: 'declarationAttribute',
  interface: 'declarationInterface',
  manifest: 'declarationManifest',
  native: 'declarationNative',
};

/** 卸载残留状态（`plugins.attention` 命名空间） */
export const RESIDUE_STATUS_KEYS: Record<string, string> = {
  unknown: 'statusUnknown',
  clean: 'statusClean',
  'restart-pending': 'statusRestartPending',
  'leak-suspected': 'statusLeakSuspected',
  'no-load-context': 'statusNoLoadContext',
  'stale-backup': 'staleBackup',
};

/** 待重启 `reason`（`plugins.attention` 命名空间） */
export const RESTART_REASON_KEYS: Record<string, string> = {
  unknown: 'reasonUnknown',
  unload: 'reasonUnload',
  disable: 'reasonDisable',
  upgrade: 'reasonUpgrade',
  contract: 'reasonContract',
};

/** 身份拒绝码（`task` 命名空间） */
export const IDENTITY_REASON_KEYS: Record<string, string> = {
  unknown: 'identityReasonUnknown',
  reservedPrefix: 'identityReasonReservedPrefix',
  reservedMountSlot: 'identityReasonReservedMountSlot',
};

/** 磁盘卷驱动器类型（`hostMonitor` 命名空间） */
export const DRIVE_TYPE_KEYS: Record<string, string> = {
  unknown: 'driveTypeUnknown',
  norootdirectory: 'driveTypeNoRootDirectory',
  removable: 'driveTypeRemovable',
  fixed: 'driveTypeFixed',
  network: 'driveTypeNetwork',
  cdrom: 'driveTypeCdRom',
  ram: 'driveTypeRam',
};

/** 在映射表中查键 */
export function enumMessageKey(table: Record<string, string>, value: string): string {
  const key = table[value];
  if (key !== undefined) return key;
  return table.unknown ?? 'unknown';
}

/** 插件状态翻译键 */
export function pluginStateKey(state: string): string {
  return enumMessageKey(PLUGIN_STATE_KEYS, state);
}

/** 挂载槽位翻译键 */
export function pluginSlotKey(slot: string): string {
  return enumMessageKey(PLUGIN_SLOT_KEYS, slot);
}

/** 作者信任状态翻译键 */
export function pluginTrustKey(status: string): string {
  return enumMessageKey(PLUGIN_TRUST_KEYS, status);
}

/** 发现状态翻译键 */
export function discoveryStatusKey(status: string): string {
  return enumMessageKey(DISCOVERY_STATUS_KEYS, status);
}

/** 发现声明方式翻译键 */
export function discoveryDeclarationKey(kind: string): string {
  return enumMessageKey(DISCOVERY_DECLARATION_KEYS, kind);
}

/** 残留状态翻译键 */
export function residueStatusKey(status: string): string {
  return enumMessageKey(RESIDUE_STATUS_KEYS, status);
}

/** 待重启 `reason` 翻译键 */
export function restartReasonKey(reason: string): string {
  return enumMessageKey(RESTART_REASON_KEYS, reason);
}

/** 身份拒绝码翻译键 */
export function identityReasonKey(reason: string): string {
  return enumMessageKey(IDENTITY_REASON_KEYS, reason);
}

/** 磁盘卷驱动器类型翻译键 */
export function driveTypeKey(driveType: string): string {
  return enumMessageKey(DRIVE_TYPE_KEYS, driveType.toLowerCase());
}
