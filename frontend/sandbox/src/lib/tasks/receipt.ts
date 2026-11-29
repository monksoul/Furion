import type {
  CleanupDeadLetter,
  PendingRestart,
  PluginDetail,
  PluginRow,
  Residue
} from '@/lib/api/schemas';

/**
 * 操作回执结论
 *
 * completed 表示回读到的资源状态符合预期；pending-* 表示操作已落到后端台账，
 * 仍需重启或后台清理；failed 表示回读到的资源状态为失败；accepted 表示请求成功但无法确认结果。
 */
export type ReceiptOutcome = 'completed' | 'pending-restart' | 'pending-cleanup' | 'cleanup-blocked' | 'failed' | 'accepted';

/** 一次写操作后回读到的证据；读取失败的接口以空值参与判定。 */
export interface OperationEvidence {
  /** 目标插件标识。 */
  pluginId: string;
  /** 列表行；插件不在列表时为 null。 */
  row: PluginRow | null;
  /** 详情；插件不存在或接口失败时为 null。 */
  detail: PluginDetail | null;
  /** 待重启台账。 */
  pendingRestarts: PendingRestart[];
  /** 待清理文件。 */
  pendingCleanup: string[];
  /** 放弃清理的死信。 */
  deadLetters: CleanupDeadLetter[];
  /** 卸载残留报告。 */
  residues: Residue[];
  /** 操作开始前记录的版本；未知时为 null。 */
  versionBefore: string | null;
  /** 每个证据来源是否读取成功；读取失败时对应空值不能证明“没有异常”。 */
  reads: EvidenceReads;
}

/** 回读证据的来源可用性。 */
export interface EvidenceReads {
  /** 插件列表读取成功。 */
  list: boolean;
  /** 插件详情读取成功。 */
  detail: boolean;
  /** 待重启台账读取成功。 */
  pendingRestarts: boolean;
  /** 待清理台账读取成功。 */
  pendingCleanup: boolean;
  /** 清理死信读取成功。 */
  deadLetters: boolean;
  /** 卸载残留报告读取成功。 */
  residue: boolean;
}

/** 任务上保存的操作回执。 */
export interface OperationReceipt {
  /** 回执结论。 */
  outcome: ReceiptOutcome;
  /** 结论主文案的翻译键。 */
  messageKey: string;
  /** 结论限定说明的翻译键；说明结论的证据边界，没有时为空。 */
  caveatKey: string | null;
  /** 下一步建议的翻译键；没有时为空。 */
  nextStepKey: string | null;
  /** 待重启原因；非待重启结论时为空。 */
  reason: string | null;
  /** 升级暂存的目标版本；非升级暂存时为空。 */
  targetVersion: string | null;
  /** 宿主或插件给出的原文说明；没有时为空。 */
  detail: string | null;
}

/** 结论对应的任务阶段文案键。 */
export function receiptStageKey(outcome: ReceiptOutcome): string {
  switch (outcome) {
    case 'completed': return 'stage.completed';
    case 'pending-restart': return 'stage.pendingRestart';
    case 'pending-cleanup': return 'stage.pendingCleanup';
    case 'cleanup-blocked': return 'stage.cleanupBlocked';
    case 'failed': return 'stage.receiptFailed';
    default: return 'stage.accepted';
  }
}

/** 详情优先的插件状态。 */
function stateOf(evidence: OperationEvidence): string | null {
  return evidence.detail?.identity.state ?? evidence.row?.state ?? null;
}

/** 待重启台账中匹配原因的第一条记录。 */
function restartOf(evidence: OperationEvidence, reasons: readonly string[]): PendingRestart | null {
  return evidence.pendingRestarts.find((entry) => entry.pluginId === evidence.pluginId && reasons.includes(entry.reason)) ?? null;
}

/** 目标插件的残留报告。 */
function residueOf(evidence: OperationEvidence): Residue | null {
  return evidence.residues.find((entry) => entry.pluginId === evidence.pluginId) ?? null;
}

/** 目标插件是否仍在列表。 */
function stillListed(evidence: OperationEvidence): boolean {
  return evidence.row !== null;
}

/** 构造一条回执。 */
function receipt(outcome: ReceiptOutcome, messageKey: string, options: { caveatKey?: string | null; nextStepKey?: string | null; reason?: string | null; targetVersion?: string | null; detail?: string | null } = {}): OperationReceipt {
  return {
    outcome,
    messageKey,
    caveatKey: options.caveatKey ?? null,
    nextStepKey: options.nextStepKey ?? null,
    reason: options.reason ?? null,
    targetVersion: options.targetVersion ?? null,
    detail: options.detail ?? null
  };
}

/**
 * 安装/升级的回执判定
 *
 * @param kind 任务类型
 * @param evidence 回读证据
 * @returns 回执
 */
export function buildPackageReceipt(kind: 'install' | 'upgrade', evidence: OperationEvidence): OperationReceipt {
  const state = stateOf(evidence);
  const failedDetail = evidence.detail?.identity.failure ?? null;
  if (kind === 'install') {
    if (evidence.row === null && evidence.detail === null) {
      return receipt('accepted', 'task.receipt.notListed', { nextStepKey: 'task.receipt.refreshList' });
    }
    if (state === 'failed') {
      return receipt('failed', 'task.receipt.installFailed', { nextStepKey: 'task.receipt.reEnable', detail: failedDetail });
    }
    if (state === 'enabled') {
      return receipt('completed', 'task.receipt.installed');
    }
    if (state === 'installed' || state === 'disabled') {
      return receipt('completed', 'task.receipt.installedInactive', { nextStepKey: 'task.receipt.enableToRun' });
    }
    return receipt('accepted', 'task.receipt.installUnconfirmed', { nextStepKey: 'task.receipt.checkEvents' });
  }

  const staged = restartOf(evidence, ['upgrade']);
  if (staged !== null) {
    return receipt('pending-restart', 'task.receipt.upgradeStaged', {
      nextStepKey: 'task.receipt.restartHost',
      reason: staged.reason,
      targetVersion: staged.version
    });
  }
  if (state === 'failed') {
    return receipt('failed', 'task.receipt.upgradeFailed', { nextStepKey: 'task.receipt.checkEvents', detail: failedDetail });
  }
  const versionAfter = evidence.row?.version ?? evidence.detail?.identity.version ?? null;
  if (evidence.versionBefore !== null && versionAfter !== null && versionAfter !== evidence.versionBefore) {
    return receipt('completed', 'task.receipt.upgraded', { targetVersion: versionAfter });
  }
  return receipt('accepted', 'task.receipt.upgradeUnconfirmed', { nextStepKey: 'task.receipt.checkEvents' });
}

/**
 * 生命周期动作的回执判定
 *
 * @param kind 启停类动作或卸载
 * @param evidence 回读证据
 * @returns 回执
 */
export function buildLifecycleReceipt(kind: 'enable' | 'disable' | 'reload' | 'uninstall', evidence: OperationEvidence): OperationReceipt {
  if (kind === 'uninstall') return buildUninstallReceipt(evidence);

  const state = stateOf(evidence);
  const failedDetail = evidence.detail?.identity.failure ?? null;
  if (kind === 'enable') {
    if (state === 'enabled') return receipt('completed', 'task.receipt.enabled');
    if (state === 'failed') return receipt('failed', 'task.receipt.enableFailed', { nextStepKey: 'task.receipt.checkEvents', detail: failedDetail });
    return receipt('accepted', 'task.receipt.enableUnconfirmed', { nextStepKey: 'task.receipt.refreshList' });
  }
  if (kind === 'disable') {
    if (state === 'disabled') {
      const pending = restartOf(evidence, ['disable']);
      if (pending !== null) {
        return receipt('pending-restart', 'task.receipt.disabledPendingRestart', { nextStepKey: 'task.receipt.restartHost', reason: pending.reason });
      }
      return receipt('completed', 'task.receipt.disabled');
    }
    return receipt('accepted', 'task.receipt.disableUnconfirmed', { nextStepKey: 'task.receipt.checkEvents' });
  }
  if (state === 'failed') {
    return receipt('failed', 'task.receipt.reloadFailed', { nextStepKey: 'task.receipt.checkEvents', detail: failedDetail });
  }
  const pending = restartOf(evidence, ['unload']);
  if (pending !== null) {
    return receipt('pending-restart', 'task.receipt.reloadedPendingRestart', { nextStepKey: 'task.receipt.restartHost', reason: pending.reason });
  }
  if (state === 'enabled') return receipt('completed', 'task.receipt.reloaded');
  return receipt('accepted', 'task.receipt.reloadUnconfirmed', { nextStepKey: 'task.receipt.checkEvents' });
}

/**
 * 卸载回执：先看清理死信与待清理，再看待重启，最后看残留报告。
 *
 * 残留报告为空、为 clean 或读取失败都不能证明零残留；只有报告存在时才能引用它的结论。
 */
function buildUninstallReceipt(evidence: OperationEvidence): OperationReceipt {
  if (stillListed(evidence)) {
    return receipt('accepted', 'task.receipt.uninstallUnconfirmed', { nextStepKey: 'task.receipt.refreshList' });
  }
  const deadLetter = evidence.deadLetters.find((entry) => entry.pluginId === evidence.pluginId);
  if (deadLetter !== undefined) {
    return receipt('cleanup-blocked', 'task.receipt.cleanupBlocked', { nextStepKey: 'task.receipt.manualCleanup' });
  }
  if (evidence.pendingCleanup.includes(evidence.pluginId)) {
    return receipt('pending-cleanup', 'task.receipt.cleanupPending', { nextStepKey: 'task.receipt.restartOrWait' });
  }
  const pending = restartOf(evidence, ['unload', 'disable']);
  if (pending !== null) {
    return receipt('pending-restart', 'task.receipt.uninstalledPendingRestart', { nextStepKey: 'task.receipt.restartHost', reason: pending.reason });
  }
  const residue = residueOf(evidence);
  if (residue !== null && residue.status === 'restart-pending') {
    return receipt('pending-restart', 'task.receipt.uninstalledPendingRestart', { nextStepKey: 'task.receipt.restartHost', reason: 'unload' });
  }
  if (residue !== null && residue.status === 'leak-suspected') {
    return receipt('cleanup-blocked', 'task.receipt.residueLeak', { nextStepKey: 'task.receipt.checkResidueThenRestart' });
  }
  // 卸载只需 plugins.uninstall，回读台账需要 plugins.view；任一来源读取失败，
  // 空值就不能证明“没有待清理/待重启/死信/残留”，只能按待确认呈现。
  const confirmed = evidence.reads.list
    && evidence.reads.pendingRestarts
    && evidence.reads.pendingCleanup
    && evidence.reads.deadLetters
    && evidence.reads.residue;
  if (!confirmed) {
    return receipt('accepted', 'task.receipt.uninstallEvidenceMissing', { nextStepKey: 'task.receipt.refreshList' });
  }
  if (residue === null) {
    return receipt('completed', 'task.receipt.uninstalledNoReport', { caveatKey: 'task.receipt.caveatNoResidueReport' });
  }
  if (residue.status === 'no-load-context') {
    return receipt('completed', 'task.receipt.uninstalledNoLoadContext');
  }
  if (residue.status === 'clean') {
    return receipt('completed', 'task.receipt.uninstalled', { caveatKey: 'task.receipt.caveatClean' });
  }
  return receipt('accepted', 'task.receipt.uninstallResidueUnknown', { nextStepKey: 'task.receipt.checkResidueThenRestart' });
}
