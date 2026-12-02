import type { ComponentType, SVGProps } from 'react';
import { AlertTriangle, PackageX, RotateCcw, Trash2 } from 'lucide-react';
import { healthDotTone, type DotTone, type IconTone } from '@/lib/status-tone';
import { residuePresentation, restartReasonPresentation } from '@/lib/attention-residue';

/** 待处理事项的类型 */
export type AttentionKind = 'health' | 'residue' | 'pending-restart' | 'pending-cleanup' | 'cleanup-blocked';

/** 事项的动作目标 */
export type AttentionAction = 'open-health' | 'open-residue' | 'view-pending';

/** 严重度，数值越小越靠前 */
export type AttentionSeverity = 1 | 2 | 3 | 4 | 5 | 6;

/** 图标组件类型 */
export type AttentionIcon = ComponentType<SVGProps<SVGSVGElement>>;

/** 待处理事项的呈现结果 */
export interface AttentionPresentation {
  /** `attention` 命名空间下的类型文案键 */
  labelKey: 'healthFailure' | 'residue' | 'pendingRestart' | 'pendingCleanup' | 'cleanupBlocked';
  /** 状态文案键；没有状态时为 null */
  statusKey: string | null;
  /** 状态文案的命名空间；没有状态时为 null */
  statusNamespace: 'status' | 'plugins.attention' | null;
  /** `plugins.attention` 命名空间下的备注键；没有备注时为 null */
  noteKey: string | null;
  /** `attention` 命名空间下的下一步键 */
  nextStepKey: string;
  /** 状态点语气 */
  tone: DotTone;
  /** 条目图标 */
  icon: AttentionIcon;
  /** 动作目标 */
  action: AttentionAction;
  /** 是否支持宿主重启收尾 */
  restartable: boolean;
}

export { residuePresentation, restartReasonPresentation } from '@/lib/attention-residue';
export type { ResiduePresentation, RestartReasonPresentation } from '@/lib/attention-residue';

/** 健康状态文案键；未知值返回 `unknown` */
function healthStatusKey(status: string): 'healthy' | 'degraded' | 'unhealthy' | 'unknown' {
  if (status === 'healthy' || status === 'degraded' || status === 'unhealthy') return status;
  return 'unknown';
}

/**
 * 待处理事项的呈现映射
 *
 * @param kind 条目类型
 * @param status 状态值；没有时为 null
 * @param reason 待重启事项的 `reason`，`status` 为空时用它
 * @returns 文案键、下一步、语气、图标、动作目标与重启能力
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
 * 待处理事项的严重度
 *
 * @param kind 条目类型
 * @param status 状态值；没有时为 null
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
 * 状态点语气到图标语气
 *
 * @param tone 状态点语气
 * @returns 图标语气；中性用次要文字色
 */
export function attentionIconTone(tone: DotTone): IconTone {
  return tone === 'neutral' ? 'secondary' : tone;
}
