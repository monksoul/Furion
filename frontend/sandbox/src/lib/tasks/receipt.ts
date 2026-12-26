import type { CleanupDeadLetter, PendingRestart, PluginDetail, PluginRow, Residue } from '@/lib/api/schemas';

/** 回执结论 */
export type ReceiptOutcome =
  'completed' | 'pending-restart' | 'pending-cleanup' | 'cleanup-blocked' | 'failed' | 'accepted';

/** 写操作后回读的证据 */
export interface OperationEvidence {
  /** 目标插件标识 */
  pluginId: string;
  /** 列表行 */
  row: PluginRow | null;
  /** 详情 */
  detail: PluginDetail | null;
  /** 待重启台账 */
  pendingRestarts: PendingRestart[];
  /** 待清理文件 */
  pendingCleanup: string[];
  /** 放弃清理的死信 */
  deadLetters: CleanupDeadLetter[];
  /** 卸载残留报告 */
  residues: Residue[];
  /** 操作前的版本 */
  versionBefore: string | null;
  /** 每个证据来源是否读取成功 */
  reads: EvidenceReads;
}

/** 回读证据的来源可用性 */
export interface EvidenceReads {
  /** 插件列表读取成功 */
  list: boolean;
  /** 插件详情读取成功 */
  detail: boolean;
  /** 待重启台账读取成功 */
  pendingRestarts: boolean;
  /** 待清理台账读取成功 */
  pendingCleanup: boolean;
  /** 清理死信读取成功 */
  deadLetters: boolean;
  /** 卸载残留报告读取成功 */
  residue: boolean;
}

/** 任务上保存的操作回执 */
export interface OperationReceipt {
  /** 回执结论 */
  outcome: ReceiptOutcome;
  /** 结论主文案的翻译键 */
  messageKey: string;
  /** 结论限定语的翻译键 */
  caveatKey: string | null;
  /** 下一步的翻译键 */
  nextStepKey: string | null;
  /** 待重启的 `reason` */
  reason: string | null;
  /** 升级暂存的目标版本 */
  targetVersion: string | null;
  /** 宿主或插件给出的原文 */
  detail: string | null;
}

/** 结论对应的任务阶段文案键 */
export function receiptStageKey(outcome: ReceiptOutcome): string {
  switch (outcome) {
    case 'completed':
      return 'stage.completed';
    case 'pending-restart':
      return 'stage.pendingRestart';
    case 'pending-cleanup':
      return 'stage.pendingCleanup';
    case 'cleanup-blocked':
      return 'stage.cleanupBlocked';
    case 'failed':
      return 'stage.receiptFailed';
    default:
      return 'stage.accepted';
  }
}

/** 取详情或列表行的插件状态 */
function stateOf(evidence: OperationEvidence): string | null {
  return evidence.detail?.identity.state ?? evidence.row?.state ?? null;
}

/** 待重启台账中 `reason` 匹配的第一条记录 */
function restartOf(evidence: OperationEvidence, reasons: readonly string[]): PendingRestart | null {
  return (
    evidence.pendingRestarts.find((entry) => entry.pluginId === evidence.pluginId && reasons.includes(entry.reason)) ??
    null
  );
}

/** 目标插件的残留报告 */
function residueOf(evidence: OperationEvidence): Residue | null {
  return evidence.residues.find((entry) => entry.pluginId === evidence.pluginId) ?? null;
}

/** 目标插件是否仍在列表 */
function stillListed(evidence: OperationEvidence): boolean {
  return evidence.row !== null;
}

/** 激活失败并登记待重启时的回执 */
function contractPendingReceipt(evidence: OperationEvidence): OperationReceipt | null {
  const pending = restartOf(evidence, ['contract', 'upgrade', 'unload', 'disable']);
  if (pending === null) return null;
  return receipt('pending-restart', 'task.receipt.pendingRestartContract', {
    nextStepKey: 'task.receipt.restartHost',
    reason: pending.reason,
    targetVersion: pending.version,
    detail: evidence.detail?.identity.failure ?? null,
  });
}

/** 构造一条回执 */
function receipt(
  outcome: ReceiptOutcome,
  messageKey: string,
  options: {
    caveatKey?: string | null;
    nextStepKey?: string | null;
    reason?: string | null;
    targetVersion?: string | null;
    detail?: string | null;
  } = {},
): OperationReceipt {
  return {
    outcome,
    messageKey,
    caveatKey: options.caveatKey ?? null,
    nextStepKey: options.nextStepKey ?? null,
    reason: options.reason ?? null,
    targetVersion: options.targetVersion ?? null,
    detail: options.detail ?? null,
  };
}

/** 安装或升级的回执 */
export function buildPackageReceipt(kind: 'install' | 'upgrade', evidence: OperationEvidence): OperationReceipt {
  const state = stateOf(evidence);
  const failedDetail = evidence.detail?.identity.failure ?? null;
  if (kind === 'install') {
    if (evidence.row === null && evidence.detail === null) {
      return receipt('accepted', 'task.receipt.notListed', { nextStepKey: 'task.receipt.refreshList' });
    }
    if (state === 'failed') {
      const pending = contractPendingReceipt(evidence);
      if (pending !== null) return pending;
      return receipt('failed', 'task.receipt.installFailed', {
        nextStepKey: 'task.receipt.reEnable',
        detail: failedDetail,
      });
    }
    const pending = restartOf(evidence, ['contract', 'upgrade', 'unload', 'disable']);
    if (pending !== null) {
      return receipt('pending-restart', 'task.receipt.installPendingRestart', {
        nextStepKey: 'task.receipt.restartHost',
        reason: pending.reason,
        targetVersion: pending.version,
      });
    }
    if (state === 'enabled') {
      return receipt('completed', 'task.receipt.installed');
    }
    if (state === 'installed' || state === 'disabled') {
      return receipt('completed', 'task.receipt.installedInactive', { nextStepKey: 'task.receipt.enableToRun' });
    }
    return receipt('accepted', 'task.receipt.installUnconfirmed', { nextStepKey: 'task.receipt.checkEvents' });
  }

  if (state === 'failed') {
    const pending = contractPendingReceipt(evidence);
    if (pending !== null) return pending;
    return receipt('failed', 'task.receipt.upgradeFailed', {
      nextStepKey: 'task.receipt.checkEvents',
      detail: failedDetail,
    });
  }
  const staged = restartOf(evidence, ['upgrade', 'contract']);
  if (staged !== null) {
    return receipt('pending-restart', 'task.receipt.upgradeStaged', {
      nextStepKey: 'task.receipt.restartHost',
      reason: staged.reason,
      targetVersion: staged.version,
    });
  }
  const versionAfter = evidence.row?.version ?? evidence.detail?.identity.version ?? null;
  const restarted = restartOf(evidence, ['unload', 'disable']);
  if (restarted !== null) {
    return receipt('pending-restart', 'task.receipt.upgradePendingRestart', {
      nextStepKey: 'task.receipt.restartHost',
      reason: restarted.reason,
      targetVersion:
        evidence.versionBefore !== null && versionAfter !== null && versionAfter !== evidence.versionBefore
          ? versionAfter
          : null,
    });
  }
  if (evidence.versionBefore !== null && versionAfter !== null && versionAfter !== evidence.versionBefore) {
    if (state === 'enabled' || state === null) {
      return receipt('completed', 'task.receipt.upgraded', { targetVersion: versionAfter });
    }
    return receipt('completed', 'task.receipt.upgradedInactive', {
      nextStepKey: 'task.receipt.enableToRun',
      targetVersion: versionAfter,
    });
  }
  if (evidence.versionBefore !== null && versionAfter === evidence.versionBefore) {
    if (state === 'enabled') {
      return receipt('completed', 'task.receipt.upgradedSameVersion');
    }
    if (state === 'disabled' || state === 'installed') {
      return receipt('completed', 'task.receipt.upgradedSameVersionInactive', {
        nextStepKey: 'task.receipt.enableToRun',
      });
    }
  }
  return receipt('accepted', 'task.receipt.upgradeUnconfirmed', { nextStepKey: 'task.receipt.checkEvents' });
}

/** 生命周期动作的回执 */
export function buildLifecycleReceipt(
  kind: 'enable' | 'disable' | 'reload' | 'uninstall',
  evidence: OperationEvidence,
): OperationReceipt {
  if (kind === 'uninstall') return buildUninstallReceipt(evidence);

  const state = stateOf(evidence);
  const failedDetail = evidence.detail?.identity.failure ?? null;
  if (kind === 'enable') {
    if (state === 'enabled') return receipt('completed', 'task.receipt.enabled');
    if (state === 'failed') {
      const pending = contractPendingReceipt(evidence);
      if (pending !== null) return pending;
      return receipt('failed', 'task.receipt.enableFailed', {
        nextStepKey: 'task.receipt.checkEvents',
        detail: failedDetail,
      });
    }
    return receipt('accepted', 'task.receipt.enableUnconfirmed', { nextStepKey: 'task.receipt.refreshList' });
  }
  if (kind === 'disable') {
    if (state === 'disabled') {
      const pending = restartOf(evidence, ['disable']);
      if (pending !== null) {
        return receipt('pending-restart', 'task.receipt.disabledPendingRestart', {
          nextStepKey: 'task.receipt.restartHost',
          reason: pending.reason,
        });
      }
      return receipt('completed', 'task.receipt.disabled');
    }
    return receipt('accepted', 'task.receipt.disableUnconfirmed', { nextStepKey: 'task.receipt.checkEvents' });
  }
  if (state === 'failed') {
    return receipt('failed', 'errors.reloadFailed.message', {
      nextStepKey: 'task.receipt.checkEvents',
      detail: failedDetail,
    });
  }
  const pending = restartOf(evidence, ['unload', 'contract']);
  if (pending !== null) {
    return receipt('pending-restart', 'task.receipt.reloadedPendingRestart', {
      nextStepKey: 'task.receipt.restartHost',
      reason: pending.reason,
    });
  }
  if (state === 'enabled') return receipt('completed', 'task.receipt.reloaded');
  return receipt('accepted', 'task.receipt.reloadUnconfirmed', { nextStepKey: 'task.receipt.checkEvents' });
}

/** 卸载回执 */
function buildUninstallReceipt(evidence: OperationEvidence): OperationReceipt {
  if (stillListed(evidence)) {
    return receipt('accepted', 'task.receipt.uninstallUnconfirmed', { nextStepKey: 'task.receipt.refreshList' });
  }
  const deadLetter = evidence.deadLetters.find((entry) => entry.pluginId === evidence.pluginId);
  if (deadLetter !== undefined) {
    return receipt('cleanup-blocked', 'task.receipt.cleanupBlocked', { nextStepKey: 'task.receipt.manualCleanup' });
  }
  const pending = restartOf(evidence, ['unload', 'disable']);
  if (pending !== null) {
    return receipt('pending-restart', 'task.receipt.uninstalledPendingRestart', {
      nextStepKey: 'task.receipt.restartHost',
      reason: pending.reason,
    });
  }
  if (evidence.pendingCleanup.includes(evidence.pluginId)) {
    return receipt('pending-cleanup', 'task.receipt.cleanupPending', {
      nextStepKey: 'task.receipt.waitBackgroundCleanup',
    });
  }
  const residue = residueOf(evidence);
  if (residue !== null && residue.status === 'restart-pending') {
    return receipt('pending-restart', 'task.receipt.uninstalledPendingRestart', {
      nextStepKey: 'task.receipt.restartHost',
      reason: 'unload',
    });
  }
  if (residue !== null && residue.status === 'leak-suspected') {
    return receipt('cleanup-blocked', 'task.receipt.residueLeak', {
      nextStepKey: 'task.receipt.checkResidueThenRestart',
    });
  }
  const confirmed =
    evidence.reads.list &&
    evidence.reads.pendingRestarts &&
    evidence.reads.pendingCleanup &&
    evidence.reads.deadLetters &&
    evidence.reads.residue;
  if (!confirmed) {
    return receipt('accepted', 'task.receipt.uninstallEvidenceMissing', { nextStepKey: 'task.receipt.refreshList' });
  }
  if (residue === null) {
    return receipt('completed', 'task.receipt.uninstalledNoReport', {
      caveatKey: 'task.receipt.caveatNoResidueReport',
    });
  }
  if (residue.status === 'no-load-context') {
    return receipt('completed', 'task.receipt.uninstalledNoLoadContext');
  }
  if (residue.status === 'clean') {
    return receipt('completed', 'task.receipt.uninstalled', {
      caveatKey: residue.staleBackup ? 'task.receipt.caveatStaleBackup' : 'task.receipt.caveatClean',
    });
  }
  return receipt('accepted', 'task.receipt.uninstallResidueUnknown', {
    nextStepKey: 'task.receipt.checkResidueThenRestart',
  });
}
