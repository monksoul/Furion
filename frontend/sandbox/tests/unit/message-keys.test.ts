import { describe, expect, it } from 'vitest';
import en from '../../messages/en.json';
import zhCN from '../../messages/zh-CN.json';
import {
  DISCOVERY_DECLARATION_KEYS,
  DISCOVERY_STATUS_KEYS,
  PLUGIN_SLOT_KEYS,
  PLUGIN_STATE_KEYS,
  RESIDUE_STATUS_KEYS,
  RESTART_REASON_KEYS,
} from '@/lib/enums';
import { CAPABILITY_KEYS } from '@/lib/constants';

function read(messages: unknown, path: string): unknown {
  return path.split('.').reduce<unknown>((node, key) => {
    if (typeof node !== 'object' || node === null) return undefined;
    return (node as Record<string, unknown>)[key];
  }, messages);
}

const TASK_KINDS = ['install', 'upgrade', 'enable', 'disable', 'reload', 'uninstall', 'restart'] as const;

const TASK_STAGES = [
  'queued',
  'uploading',
  'downloading',
  'completed',
  'failed',
  'canceled',
  'canceling',
  'interrupted',
  'trustRequired',
  'identityRequired',
  'uninstalling',
  'enable',
  'disable',
  'reload',
  'restarting',
  'restartFailed',
  'waitingForHost',
  'restarted',
  'restartTimeout',
  'uninstall',
] as const;

const TASK_STATUS_KEYS = [
  'running',
  'waiting',
  'success',
  'pending',
  'blocked',
  'error',
  'canceled',
  'interrupted',
  'needsAction',
] as const;

const PLUGIN_ACTIONS = ['Enable', 'Disable', 'Reload', 'Uninstall'] as const;

const SHORTCUT_KEYS = ['palette', 'search', 'help', 'close', 'overview', 'plugins', 'runtime', 'observe'] as const;

const FLASH_KEYS = [
  'auth.revokeFailed',
  'auth.passwordChanged',
  'auth.passwordChangedDescription',
  'auth.setupComplete',
  'auth.setupCompleteDescription',
] as const;

const DYNAMIC_KEYS = [
  ...TASK_KINDS.map((kind) => 'task.kind' + kind.charAt(0).toUpperCase() + kind.slice(1)),
  ...TASK_STAGES.map((stage) => 'task.stage.' + stage),
  ...TASK_STATUS_KEYS.map((status) => 'task.status.' + status),
  ...PLUGIN_ACTIONS.map((action) => 'command.pluginAction' + action),
  ...CAPABILITY_KEYS.map((capability) => 'account.cap_' + capability),
  ...SHORTCUT_KEYS.map((key) => 'shortcuts.' + key),
  ...FLASH_KEYS,
  ...Object.values(PLUGIN_STATE_KEYS).map((key) => 'plugins.' + key),
  ...Object.values(PLUGIN_SLOT_KEYS).map((key) => 'plugins.' + key),
  ...Object.values(DISCOVERY_STATUS_KEYS).map((key) => 'observe.' + key),
  ...Object.values(DISCOVERY_DECLARATION_KEYS).map((key) => 'observe.' + key),
  ...Object.values(RESIDUE_STATUS_KEYS).map((key) => 'plugins.attention.' + key),
  ...Object.values(RESTART_REASON_KEYS).map((key) => 'plugins.attention.' + key),
];

describe('动态翻译键', () => {
  it('每个由枚举拼装的键在中英文里都存在', () => {
    const missingZh = DYNAMIC_KEYS.filter((key) => read(zhCN, key) === undefined);
    const missingEn = DYNAMIC_KEYS.filter((key) => read(en, key) === undefined);

    expect(missingZh, '缺少中文文案：' + missingZh.join(', ')).toEqual([]);
    expect(missingEn, '缺少英文文案：' + missingEn.join(', ')).toEqual([]);
  });

  it('动态键的文案都不是空字符串', () => {
    const empty = DYNAMIC_KEYS.filter((key) => {
      const zhValue = read(zhCN, key);
      const enValue = read(en, key);
      return (
        typeof zhValue !== 'string' ||
        zhValue.trim().length === 0 ||
        typeof enValue !== 'string' ||
        enValue.trim().length === 0
      );
    });
    expect(empty).toEqual([]);
  });
});
