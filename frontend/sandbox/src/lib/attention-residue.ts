import { enumMessageKey, RESIDUE_STATUS_KEYS, RESTART_REASON_KEYS } from '@/lib/enums';
import type { DotTone } from '@/lib/status-tone';

/** 残留状态的标签、备注、语气与下一步 */
export interface ResiduePresentation {
  /** `plugins.attention` 命名空间下的标签键 */
  labelKey: string;
  /** `plugins.attention` 命名空间下的备注键 */
  noteKey: string;
  /** `attention` 命名空间下的下一步键 */
  nextStepKey: string;
  /** 状态点语气 */
  tone: DotTone;
}

/** 待重启 `reason` 的标签与下一步 */
export interface RestartReasonPresentation {
  /** `plugins.attention` 命名空间下的标签键 */
  labelKey: string;
  /** `attention` 命名空间下的下一步键 */
  nextStepKey: string;
}

/** `reason` 到下一步文案键；未知值用默认键 */
const RESTART_NEXT_STEP_KEYS: Record<string, string> = {
  unload: 'nextRestartUnload',
  disable: 'nextRestartDisable',
  upgrade: 'nextRestartUpgrade',
  contract: 'nextRestartContract'
};

/** 残留状态到下一步文案键；未知值用默认键 */
const RESIDUE_NEXT_STEP_KEYS: Record<string, string> = {
  clean: 'nextResidueClean',
  'no-load-context': 'nextResidueNoLoadContext',
  'restart-pending': 'nextResidueRestartPending',
  'leak-suspected': 'nextResidueLeak'
};

/**
 * 待重启 `reason` 的标签键与下一步键
 *
 * @param reason 后端 `pending-restarts[].reason`
 * @returns 标签键与下一步键
 */
export function restartReasonPresentation(reason: string): RestartReasonPresentation {
  return {
    labelKey: enumMessageKey(RESTART_REASON_KEYS, reason),
    nextStepKey: RESTART_NEXT_STEP_KEYS[reason] ?? 'nextRestartUnknown'
  };
}

/**
 * 残留状态到标签、备注、语气与下一步
 *
 * `clean` 可能是后端把 `Unknown` 折叠后的值；`no-load-context` 不是干净状态
 *
 * @param status 残留状态
 * @param staleBackup 是否留有升级备份目录
 * @returns 标签键、备注键、下一步键与状态点语气
 */
export function residuePresentation(status: string, staleBackup: boolean): ResiduePresentation {
  if (status === 'stale-backup' || (status === 'clean' && staleBackup)) {
    return {
      labelKey: 'staleBackup',
      noteKey: 'staleBackupHint',
      nextStepKey: 'nextResidueStaleBackup',
      tone: 'warning'
    };
  }
  switch (status) {
    case 'clean':
      return {
        labelKey: 'statusClean',
        noteKey: 'residueMeaningClean',
        nextStepKey: 'nextResidueClean',
        tone: 'success'
      };
    case 'restart-pending':
      return {
        labelKey: 'statusRestartPending',
        noteKey: 'residueMeaningRestartPending',
        nextStepKey: 'nextResidueRestartPending',
        tone: 'warning'
      };
    case 'leak-suspected':
      return {
        labelKey: 'statusLeakSuspected',
        noteKey: 'residueMeaningLeakSuspected',
        nextStepKey: 'nextResidueLeak',
        tone: 'error'
      };
    case 'no-load-context':
      return {
        labelKey: 'statusNoLoadContext',
        noteKey: 'residueMeaningNoLoadContext',
        nextStepKey: 'nextResidueNoLoadContext',
        tone: 'neutral'
      };
    default:
      return {
        labelKey: enumMessageKey(RESIDUE_STATUS_KEYS, status),
        noteKey: 'residueMeaningUnknown',
        nextStepKey: RESIDUE_NEXT_STEP_KEYS[status] ?? 'nextResidueUnknown',
        tone: 'warning'
      };
  }
}
