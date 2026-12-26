import { describe, expect, it } from 'vitest';
import type { OperationEvidence } from '@/lib/tasks/receipt';
import { buildLifecycleReceipt, buildPackageReceipt, receiptStageKey } from '@/lib/tasks/receipt';

function evidence(overrides: Partial<OperationEvidence> = {}): OperationEvidence {
  return {
    pluginId: 'demo',
    row: null,
    detail: null,
    pendingRestarts: [],
    pendingCleanup: [],
    deadLetters: [],
    residues: [],
    versionBefore: null,
    reads: {
      list: true,
      detail: true,
      pendingRestarts: true,
      pendingCleanup: true,
      deadLetters: true,
      residue: true,
    },
    ...overrides,
  };
}

const enabledRow = {
  pluginId: 'demo',
  name: 'Demo',
  version: '2.0.0',
  state: 'enabled' as const,
  source: 'installed' as const,
  slot: 'plugin' as const,
  shape: 'inProcess' as const,
  system: false,
  iconUrl: null,
  publicPath: null,
};
const disabledRow = { ...enabledRow, state: 'disabled' as const };
const failedDetail = {
  identity: {
    pluginId: 'demo',
    name: 'Demo',
    version: '1.0.0',
    state: 'failed' as const,
    source: 'installed' as const,
    failure: 'boom',
  },
};

describe('安装回执', () => {
  it('激活失败时结论为失败', () => {
    const receipt = buildPackageReceipt(
      'install',
      evidence({ row: { ...enabledRow, state: 'failed' }, detail: failedDetail as never }),
    );
    expect(receipt.outcome).toBe('failed');
    expect(receipt.messageKey).toBe('task.receipt.installFailed');
    expect(receipt.detail).toBe('boom');
  });

  it('激活失败且登记 contract 待重启时给出重启下一步', () => {
    const receipt = buildPackageReceipt(
      'install',
      evidence({
        row: { ...enabledRow, state: 'failed' },
        detail: failedDetail as never,
        pendingRestarts: [{ pluginId: 'demo', version: '2.0.0', reason: 'contract' }],
      }),
    );
    expect(receipt.outcome).toBe('pending-restart');
    expect(receipt.messageKey).toBe('task.receipt.pendingRestartContract');
    expect(receipt.nextStepKey).toBe('task.receipt.restartHost');
    expect(receipt.reason).toBe('contract');
    expect(receipt.detail).toBe('boom');
  });

  it('已启用时结论为完成', () => {
    expect(buildPackageReceipt('install', evidence({ row: enabledRow })).outcome).toBe('completed');
  });

  it('已启用但登记待重启时不误报完成', () => {
    const receipt = buildPackageReceipt(
      'install',
      evidence({
        row: enabledRow,
        pendingRestarts: [{ pluginId: 'demo', version: '2.0.0', reason: 'unload' }],
      }),
    );
    expect(receipt.outcome).toBe('pending-restart');
    expect(receipt.messageKey).toBe('task.receipt.installPendingRestart');
    expect(receipt.nextStepKey).toBe('task.receipt.restartHost');
    expect(receipt.reason).toBe('unload');
  });

  it('已安装未启用时给出启用下一步', () => {
    const receipt = buildPackageReceipt('install', evidence({ row: { ...enabledRow, state: 'installed' } }));
    expect(receipt.outcome).toBe('completed');
    expect(receipt.nextStepKey).toBe('task.receipt.enableToRun');
  });
});

describe('升级回执', () => {
  it('版本已变化时结论为完成', () => {
    const receipt = buildPackageReceipt('upgrade', evidence({ row: enabledRow, versionBefore: '1.0.0' }));
    expect(receipt.outcome).toBe('completed');
    expect(receipt.targetVersion).toBe('2.0.0');
  });

  it('版本变化但目标未运行时给出启用下一步', () => {
    const receipt = buildPackageReceipt('upgrade', evidence({ row: disabledRow, versionBefore: '1.0.0' }));
    expect(receipt.outcome).toBe('completed');
    expect(receipt.messageKey).toBe('task.receipt.upgradedInactive');
    expect(receipt.nextStepKey).toBe('task.receipt.enableToRun');
  });

  it('升级失败且登记 contract 待重启时保留失败原因并给出重启下一步', () => {
    const receipt = buildPackageReceipt(
      'upgrade',
      evidence({
        row: { ...enabledRow, state: 'failed' },
        detail: failedDetail as never,
        versionBefore: '1.0.0',
        pendingRestarts: [{ pluginId: 'demo', version: '2.0.0', reason: 'contract' }],
      }),
    );
    expect(receipt.outcome).toBe('pending-restart');
    expect(receipt.messageKey).toBe('task.receipt.pendingRestartContract');
    expect(receipt.detail).toBe('boom');
  });

  it('版本未变且存在 contract 待重启时结论为待重启', () => {
    const receipt = buildPackageReceipt(
      'upgrade',
      evidence({
        row: { ...enabledRow, version: '1.0.0' },
        versionBefore: '1.0.0',
        pendingRestarts: [{ pluginId: 'demo', version: '2.0.0', reason: 'contract' }],
      }),
    );
    expect(receipt.outcome).toBe('pending-restart');
    expect(receipt.reason).toBe('contract');
  });

  it('版本未变且存在 upgrade 待重启时结论为待重启', () => {
    const receipt = buildPackageReceipt(
      'upgrade',
      evidence({
        row: { ...enabledRow, version: '1.0.0' },
        versionBefore: '1.0.0',
        pendingRestarts: [{ pluginId: 'demo', version: '2.0.0', reason: 'upgrade' }],
      }),
    );
    expect(receipt.outcome).toBe('pending-restart');
    expect(receipt.targetVersion).toBe('2.0.0');
    expect(receipt.reason).toBe('upgrade');
  });

  it('同版本重装完成且插件运行时结论为完成', () => {
    const receipt = buildPackageReceipt(
      'upgrade',
      evidence({ row: { ...enabledRow, version: '1.0.0' }, versionBefore: '1.0.0' }),
    );
    expect(receipt.outcome).toBe('completed');
    expect(receipt.messageKey).toBe('task.receipt.upgradedSameVersion');
  });

  it('同版本重装完成但插件未启用时给出启用下一步', () => {
    const receipt = buildPackageReceipt('upgrade', evidence({ row: disabledRow, versionBefore: '2.0.0' }));
    expect(receipt.outcome).toBe('completed');
    expect(receipt.messageKey).toBe('task.receipt.upgradedSameVersionInactive');
    expect(receipt.nextStepKey).toBe('task.receipt.enableToRun');
  });

  it('后端已返回 unload 待重启时结论为待重启', () => {
    const receipt = buildPackageReceipt(
      'upgrade',
      evidence({
        row: { ...enabledRow, version: '1.0.0' },
        versionBefore: '1.0.0',
        pendingRestarts: [{ pluginId: 'demo', version: '1.0.0', reason: 'unload' }],
      }),
    );
    expect(receipt.outcome).toBe('pending-restart');
    expect(receipt.messageKey).toBe('task.receipt.upgradePendingRestart');
    expect(receipt.nextStepKey).toBe('task.receipt.restartHost');
    expect(receipt.reason).toBe('unload');
    expect(receipt.targetVersion).toBeNull();
  });

  it('新版本已生效但旧装载上下文待重启时仍给出重启下一步', () => {
    const receipt = buildPackageReceipt(
      'upgrade',
      evidence({
        row: enabledRow,
        versionBefore: '1.0.0',
        pendingRestarts: [{ pluginId: 'demo', version: '1.0.0', reason: 'unload' }],
      }),
    );
    expect(receipt.outcome).toBe('pending-restart');
    expect(receipt.messageKey).toBe('task.receipt.upgradePendingRestart');
    expect(receipt.nextStepKey).toBe('task.receipt.restartHost');
    expect(receipt.reason).toBe('unload');
    expect(receipt.targetVersion).toBe('2.0.0');
  });

  it('服务端状态读取不完整时保持待确认', () => {
    const receipt = buildPackageReceipt(
      'upgrade',
      evidence({
        versionBefore: '1.0.0',
        reads: {
          list: false,
          detail: false,
          pendingRestarts: true,
          pendingCleanup: true,
          deadLetters: true,
          residue: true,
        },
      }),
    );
    expect(receipt.outcome).toBe('accepted');
    expect(receipt.messageKey).toBe('task.receipt.upgradeUnconfirmed');
  });
});

describe('生命周期回执', () => {
  it('禁用后仍有 disable 待重启时结论为待重启', () => {
    const receipt = buildLifecycleReceipt(
      'disable',
      evidence({
        row: disabledRow,
        pendingRestarts: [{ pluginId: 'demo', version: '1.0.0', reason: 'disable' }],
      }),
    );
    expect(receipt.outcome).toBe('pending-restart');
    expect(receipt.reason).toBe('disable');
  });

  it('启用后仍失败时结论为失败', () => {
    const receipt = buildLifecycleReceipt(
      'enable',
      evidence({ row: { ...enabledRow, state: 'failed' }, detail: failedDetail as never }),
    );
    expect(receipt.outcome).toBe('failed');
    expect(receiptStageKey(receipt.outcome)).toBe('stage.receiptFailed');
  });

  it('启用失败且登记 contract 待重启时结论为待重启', () => {
    const receipt = buildLifecycleReceipt(
      'enable',
      evidence({
        row: { ...enabledRow, state: 'failed' },
        detail: failedDetail as never,
        pendingRestarts: [{ pluginId: 'demo', version: '1.0.0', reason: 'contract' }],
      }),
    );
    expect(receipt.outcome).toBe('pending-restart');
    expect(receipt.messageKey).toBe('task.receipt.pendingRestartContract');
    expect(receipt.detail).toBe('boom');
  });

  it('重载后存在 unload 待重启时结论为待重启', () => {
    const receipt = buildLifecycleReceipt(
      'reload',
      evidence({
        row: enabledRow,
        pendingRestarts: [{ pluginId: 'demo', version: '1.0.0', reason: 'unload' }],
      }),
    );
    expect(receipt.outcome).toBe('pending-restart');
    expect(receipt.messageKey).toBe('task.receipt.reloadedPendingRestart');
  });
});

describe('卸载回执', () => {
  it('仍在列表中时保持待确认', () => {
    expect(buildLifecycleReceipt('uninstall', evidence({ row: enabledRow })).outcome).toBe('accepted');
  });

  it('死信存在时结论为清理受阻', () => {
    const receipt = buildLifecycleReceipt('uninstall', evidence({ deadLetters: [{ pluginId: 'demo', attempts: 10 }] }));
    expect(receipt.outcome).toBe('cleanup-blocked');
    expect(receipt.nextStepKey).toBe('task.receipt.manualCleanup');
  });

  it('待清理存在时结论为等待清理且不需要重启', () => {
    const receipt = buildLifecycleReceipt('uninstall', evidence({ pendingCleanup: ['demo'] }));
    expect(receipt.outcome).toBe('pending-cleanup');
    expect(receipt.messageKey).toBe('task.receipt.cleanupPending');
    expect(receipt.nextStepKey).toBe('task.receipt.waitBackgroundCleanup');
  });

  it('待重启与待清理同时存在时以待重启优先', () => {
    const receipt = buildLifecycleReceipt(
      'uninstall',
      evidence({
        pendingCleanup: ['demo'],
        pendingRestarts: [{ pluginId: 'demo', version: '1.0.0', reason: 'unload' }],
      }),
    );
    expect(receipt.outcome).toBe('pending-restart');
    expect(receipt.nextStepKey).toBe('task.receipt.restartHost');
  });

  it('unload 待重启存在时结论为待重启', () => {
    const receipt = buildLifecycleReceipt(
      'uninstall',
      evidence({ pendingRestarts: [{ pluginId: 'demo', version: '1.0.0', reason: 'unload' }] }),
    );
    expect(receipt.outcome).toBe('pending-restart');
    expect(receipt.nextStepKey).toBe('task.receipt.restartHost');
  });

  it('残留 clean 且带旧副本时给出旧副本限定', () => {
    const receipt = buildLifecycleReceipt(
      'uninstall',
      evidence({
        residues: [
          { pluginId: 'demo', status: 'clean', staleBackup: true, leaks: [], probes: [], suspectedCauses: [] },
        ],
      }),
    );
    expect(receipt.outcome).toBe('completed');
    expect(receipt.caveatKey).toBe('task.receipt.caveatStaleBackup');
  });

  it('无台账且无报告时结论为完成，但附报告缺失说明', () => {
    const receipt = buildLifecycleReceipt('uninstall', evidence());
    expect(receipt.outcome).toBe('completed');
    expect(receipt.messageKey).toBe('task.receipt.uninstalledNoReport');
    expect(receipt.caveatKey).toBe('task.receipt.caveatNoResidueReport');
  });

  it('残留状态 clean 时给出回收说明与限定条件', () => {
    const receipt = buildLifecycleReceipt(
      'uninstall',
      evidence({
        residues: [
          { pluginId: 'demo', status: 'clean', staleBackup: false, leaks: [], probes: [], suspectedCauses: [] },
        ],
      }),
    );
    expect(receipt.outcome).toBe('completed');
    expect(receipt.messageKey).toBe('task.receipt.uninstalled');
    expect(receipt.caveatKey).toBe('task.receipt.caveatClean');
  });

  it('残留报告读取失败时不给清理完成结论', () => {
    const receipt = buildLifecycleReceipt(
      'uninstall',
      evidence({
        reads: {
          list: true,
          detail: false,
          pendingRestarts: true,
          pendingCleanup: true,
          deadLetters: true,
          residue: false,
        },
      }),
    );
    expect(receipt.outcome).toBe('accepted');
    expect(receipt.messageKey).toBe('task.receipt.uninstallEvidenceMissing');
  });

  it('泄漏疑似时给出诊断入口而不是直接重启', () => {
    const receipt = buildLifecycleReceipt(
      'uninstall',
      evidence({
        residues: [
          {
            pluginId: 'demo',
            status: 'leak-suspected',
            staleBackup: false,
            leaks: [],
            probes: [],
            suspectedCauses: [],
          },
        ],
      }),
    );
    expect(receipt.outcome).toBe('cleanup-blocked');
    expect(receipt.nextStepKey).toBe('task.receipt.checkResidueThenRestart');
  });

  it('无进程内装载上下文时不参与回收判定', () => {
    const receipt = buildLifecycleReceipt(
      'uninstall',
      evidence({
        residues: [
          {
            pluginId: 'demo',
            status: 'no-load-context',
            staleBackup: false,
            leaks: [],
            probes: [],
            suspectedCauses: [],
          },
        ],
      }),
    );
    expect(receipt.messageKey).toBe('task.receipt.uninstalledNoLoadContext');
  });

  it('台账回读失败时不把空值当清理完成', () => {
    const receipt = buildLifecycleReceipt(
      'uninstall',
      evidence({
        reads: {
          list: true,
          detail: false,
          pendingRestarts: false,
          pendingCleanup: false,
          deadLetters: true,
          residue: false,
        },
      }),
    );
    expect(receipt.outcome).toBe('accepted');
    expect(receipt.messageKey).toBe('task.receipt.uninstallEvidenceMissing');
  });
});
