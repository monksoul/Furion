import type { ComponentType, SVGProps } from 'react';
import { AlertTriangle, PackageX, RotateCcw, Trash2 } from 'lucide-react';
import { healthDotTone, type DotTone, type IconTone } from '@/lib/status-tone';
import { residuePresentation, restartReasonPresentation } from '@/lib/attention-residue';

/**
 * 待处理条目的唯一呈现映射。
 *
 * 类型文案、状态文案、下一步、状态点语气、图标与动作目标都从这里取，
 * 总览队列、待处理抽屉与插件待处理页不再各自拼装。
 */

/** 待处理条目的类型。 */
export type AttentionKind = 'health' | 'residue' | 'pending-restart' | 'pending-cleanup' | 'cleanup-blocked';

/** 条目的唯一动作目标。 */
export type AttentionAction = 'open-health' | 'open-residue' | 'view-pending';

/**
 * 条目严重度，数值越小越靠前。
 *
 * 顺序固定为：清理已放弃 > 泄漏疑似 > 待重启 > 待清理 > 健康失败；
 * 残留的待重启收尾与旧副本提示排在最后，它们只是保护性收尾。
 */
export type AttentionSeverity = 1 | 2 | 3 | 4 | 5 | 6;

/** 图标组件类型。 */
export type AttentionIcon = ComponentType<SVGProps<SVGSVGElement>>;

/** 待处理条目的呈现结果。 */
export interface AttentionPresentation {
  /** 类型文案键，取 `attention` 命名空间。 */
  labelKey: 'healthFailure' | 'residue' | 'pendingRestart' | 'pendingCleanup' | 'cleanupBlocked';
  /** 状态文案键；没有状态时为 null。 */
  statusKey: string | null;
  /** 状态文案所在命名空间；没有状态时为 null。 */
  statusNamespace: 'status' | 'plugins.attention' | null;
  /** 状态说明键，取 `plugins.attention` 命名空间；没有说明时为 null。 */
  noteKey: string | null;
  /** 下一步文案键，取 `attention` 命名空间。 */
  nextStepKey: string;
  /** 状态点语气。 */
  tone: DotTone;
  /** 条目图标。 */
  icon: AttentionIcon;
  /** 动作目标。 */
  action: AttentionAction;
  /** 该类条目支持宿主重启收尾。 */
  restartable: boolean;
}

export { residuePresentation, restartReasonPresentation } from '@/lib/attention-residue';
export type { ResiduePresentation, RestartReasonPresentation } from '@/lib/attention-residue';

/** 健康状态文案键；未知取值落到 unknown。 */
function healthStatusKey(status: string): 'healthy' | 'degraded' | 'unhealthy' | 'unknown' {
  if (status === 'healthy' || status === 'degraded' || status === 'unhealthy') return status;
  return 'unknown';
}

/**
 * 待处理条目的呈现映射。
 *
 * @param kind 条目类型
 * @param status 状态值；没有状态时为 null
 * @param reason 原因值；待重启条目没有状态时用它兜底
 * @returns 类型与状态文案键、下一步、语气、图标、动作目标和重启能力
 */
export function attentionPresentation(
  kind: AttentionKind,
  status: string | null,
  reason: string | null = null
): AttentionPresentation {
  switch (kind) {
    case 'health': {
      const value = status ?? 'unknown';
      return {
        labelKey: 'healthFailure',
        statusKey: healthStatusKey(value),
        statusNamespace: 'status',
        noteKey: null,
        nextStepKey: 'nextHealth',
        tone: healthDotTone(value),
        icon: AlertTriangle,
        action: 'open-health',
        restartable: false
      };
    }
    case 'residue': {
      const residue = residuePresentation(status ?? 'unknown', status === 'stale-backup');
      return {
        labelKey: 'residue',
        statusKey: residue.labelKey,
        statusNamespace: 'plugins.attention',
        noteKey: residue.noteKey,
        nextStepKey: residue.nextStepKey,
        tone: residue.tone,
        icon: PackageX,
        action: 'open-residue',
        restartable: false
      };
    }
    case 'pending-restart': {
      const restart = restartReasonPresentation(status ?? reason ?? 'unknown');
      return {
        labelKey: 'pendingRestart',
        statusKey: restart.labelKey,
        statusNamespace: 'plugins.attention',
        noteKey: null,
        nextStepKey: restart.nextStepKey,
        tone: 'warning',
        icon: RotateCcw,
        action: 'view-pending',
        restartable: true
      };
    }
    case 'cleanup-blocked':
      return {
        labelKey: 'cleanupBlocked',
        statusKey: null,
        statusNamespace: null,
        noteKey: 'cleanupBlockedHint',
        nextStepKey: 'nextCleanupBlocked',
        tone: 'error',
        icon: Trash2,
        action: 'view-pending',
        restartable: false
      };
    default:
      return {
        labelKey: 'pendingCleanup',
        statusKey: null,
        statusNamespace: null,
        noteKey: null,
        nextStepKey: 'nextCleanup',
        tone: 'neutral',
        icon: Trash2,
        action: 'view-pending',
        restartable: false
      };
  }
}

/**
 * 待处理条目的严重度。
 *
 * @param kind 条目类型
 * @param status 状态值；没有状态时为 null
 * @returns 严重度，1 最靠前，6 最靠后
 */
export function attentionSeverity(kind: AttentionKind, status: string | null): AttentionSeverity {
  switch (kind) {
    case 'cleanup-blocked':
      return 1;
    case 'residue':
      return status === 'leak-suspected' ? 2 : 6;
    case 'pending-restart':
      return 3;
    case 'pending-cleanup':
      return 4;
    default:
      return 5;
  }
}

/**
 * 状态点语气到图标语气。
 *
 * @param tone 状态点语气
 * @returns 图标语气；中性状态改用次要文字色
 */
export function attentionIconTone(tone: DotTone): IconTone {
  return tone === 'neutral' ? 'secondary' : tone;
}
