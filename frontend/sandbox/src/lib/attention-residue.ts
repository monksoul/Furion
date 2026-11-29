import { enumMessageKey, RESIDUE_STATUS_KEYS, RESTART_REASON_KEYS } from '@/lib/enums';
import type { DotTone } from '@/lib/status-tone';

/** 残留状态的标签、说明、语气与下一步。 */
export interface ResiduePresentation {
  /** 状态标签键，取 `plugins.attention` 命名空间。 */
  labelKey: string;
  /** 状态说明键，取 `plugins.attention` 命名空间。 */
  noteKey: string;
  /** 下一步文案键，取 `attention` 命名空间。 */
  nextStepKey: string;
  /** 状态点语气。 */
  tone: DotTone;
}

/** 待重启原因的标签与下一步。 */
export interface RestartReasonPresentation {
  /** 原因标签键，取 `plugins.attention` 命名空间。 */
  labelKey: string;
  /** 下一步文案键，取 `attention` 命名空间。 */
  nextStepKey: string;
}

/** 待重启原因到下一步文案键；未知原因走兜底。 */
const RESTART_NEXT_STEP_KEYS: Record<string, string> = {
  unload: 'nextRestartUnload',
  disable: 'nextRestartDisable',
  upgrade: 'nextRestartUpgrade',
  contract: 'nextRestartContract'
};

/** 残留状态到下一步文案键；未知取值走兜底。 */
const RESIDUE_NEXT_STEP_KEYS: Record<string, string> = {
  clean: 'nextResidueClean',
  'no-load-context': 'nextResidueNoLoadContext',
  'restart-pending': 'nextResidueRestartPending',
  'leak-suspected': 'nextResidueLeak'
};

/**
 * 待重启原因的文案与下一步。
 *
 * @param reason 后端 `pending-restarts[].reason`
 * @returns 原因标签键与下一步文案键
 */
export function restartReasonPresentation(reason: string): RestartReasonPresentation {
  return {
    labelKey: enumMessageKey(RESTART_REASON_KEYS, reason),
    nextStepKey: RESTART_NEXT_STEP_KEYS[reason] ?? 'nextRestartUnknown'
  };
}

/**
 * 残留状态到标签、说明、语气与下一步。
 *
 * `clean` 只代表宿主报告已回收，HTTP 行没有 `loadContextReclaimed` 字段，
 * 后端还会把 `Unknown` 折叠成 `clean`。`no-load-context` 表示不适用进程内
 * 装载上下文回收判定，不是干净。合成值 `stale-backup` 代表旧版本副本待清理。
 *
 * @param status 残留状态
 * @param staleBackup 是否留有升级备份目录
 * @returns 状态标签键、说明键、下一步键与状态点语气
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
