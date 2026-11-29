import type { TaskStatus } from '@/stores/tasks';
import type { PluginRow } from '@/lib/api/schemas';

/**
 * 状态语义色的唯一映射。
 *
 * 颜色不单独承载含义：每个用到这些映射的界面都必须在色点或徽标旁给出文字。
 * 三种语气分别对应 Astryx 的 StatusDot、Badge 与 Icon 色板，取值互不混用。
 */

/** 状态点语气。 */
export type DotTone = 'success' | 'warning' | 'error' | 'accent' | 'neutral';

/** 徽标语气。 */
export type BadgeTone = 'neutral' | 'info' | 'success' | 'warning' | 'error';

/** 图标语气。 */
export type IconTone = 'secondary' | 'accent' | 'info' | 'success' | 'error' | 'warning';

/** 插件状态到状态点语气。 */
export function pluginStateDotTone(state: PluginRow['state']): DotTone {
  switch (state) {
    case 'enabled': return 'success';
    case 'installed': return 'accent';
    case 'failed': return 'error';
    default: return 'neutral';
  }
}

/** 健康状态到状态点语气；未知状态按中性处理。 */
export function healthDotTone(status: string): DotTone {
  if (status === 'healthy') return 'success';
  if (status === 'degraded') return 'warning';
  if (status === 'unhealthy') return 'error';
  return 'neutral';
}

/** 残留探针结果到状态点语气。 */
export function probeDotTone(status: string): DotTone {
  if (status === 'clean') return 'success';
  if (status === 'leak') return 'error';
  return 'warning';
}

/** 日志与事件级别到徽标语气。 */
export function logLevelBadgeTone(level: string): BadgeTone {
  switch (level.toLowerCase()) {
    case 'error':
    case 'critical': return 'error';
    case 'warning': return 'warning';
    case 'information':
    case 'info': return 'info';
    default: return 'neutral';
  }
}

/** 任务状态到状态点语气。 */
export function taskStatusDotTone(status: TaskStatus): DotTone {
  switch (status) {
    case 'success': return 'success';
    case 'pending': return 'warning';
    case 'blocked': return 'error';
    case 'accepted': return 'accent';
    case 'error':
    case 'interrupted': return 'error';
    case 'needs-trust':
    case 'needs-identity': return 'warning';
    case 'canceled': return 'neutral';
    default: return 'accent';
  }
}
