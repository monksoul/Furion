import { describe, expect, it } from 'vitest';
import en from '../../messages/en.json';
import zhCN from '../../messages/zh-CN.json';

/** 把嵌套文案对象拍平成点分 key，数组按叶子处理（当前文案没有数组）。 */
function flatten(value: unknown, prefix = ''): string[] {
  if (typeof value !== 'object' || value === null || Array.isArray(value)) return [prefix];
  return Object.entries(value as Record<string, unknown>).flatMap(([key, child]) =>
    flatten(child, prefix.length > 0 ? prefix + '.' + key : key)
  );
}

/** 本次新增契约能力的文案 key，中英必须同步存在。 */
const NEW_KEYS = [
  'observe.filterEventType',
  'observe.filterEventTypePlaceholder',
  'plugins.attention.deadLetters',
  'plugins.attention.deadLettersDescription',
  'plugins.attention.deadLetterPlugin',
  'plugins.attention.deadLetterAttempts',
  'plugins.attention.noDeadLetters',
  'plugins.attention.noDeadLettersDescription',
  'common.refresh',
  'plugins.attention.openHealthDetail',
  'plugins.attention.viewResidueDiagnostics',
  'plugins.attention.viewPending',
  'plugins.attention.residueDiagnosticsTitle',
  'plugins.attention.residueDiagnosticsDescription',
  'plugins.attention.residuePluginId',
  'plugins.attention.residueStatus',
  'plugins.attention.residueStaleBackup',
  'plugins.attention.noResidueReport',
  'plugins.attention.nextStepRestart',
  'plugins.attention.restartPermissionMissing',
  'plugins.attention.nextStepStaleBackup',
  'plugins.attention.nextStepClean',
  'plugins.attention.nextStepUnknown',
  'plugins.attention.healthDialogTitle',
  'plugins.attention.healthDialogDescription',
  'plugins.attention.healthCheckName',
  'plugins.attention.healthCheckStatus',
  'plugins.attention.healthCheckDescription',
  'plugins.attention.healthCheckDuration'
];

describe('i18n 文案完整性', () => {
  it('中英文 key 完全一致', () => {
    expect(flatten(en).sort()).toEqual(flatten(zhCN).sort());
  });

  it('新增契约文案在中英文同时存在', () => {
    const enKeys = new Set(flatten(en));
    const zhKeys = new Set(flatten(zhCN));
    for (const key of NEW_KEYS) {
      expect(zhKeys.has(key), '缺少中文文案：' + key).toBe(true);
      expect(enKeys.has(key), '缺少英文文案：' + key).toBe(true);
    }
  });
});
