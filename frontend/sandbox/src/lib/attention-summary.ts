import type {
  CleanupDeadLetter,
  PendingCleanup,
  PendingRestart,
  PluginHealth,
  Residue
} from '@/lib/api/schemas';
import { attentionSeverity, type AttentionKind, type AttentionSeverity } from '@/lib/attention-presentation';

/**
 * 待处理队列的唯一口径。
 *
 * 总览的 Attention 区块与插件待处理页都用这里的构建与计数函数，
 * 两页的条目、数量与排序保持同一口径。
 */

/** 待处理队列中的一项可操作事项。 */
export interface AttentionItem {
  /** 稳定标识，按类型与插件拼成。 */
  id: string;
  /** 事项类型。 */
  kind: AttentionKind;
  /** 排序用严重度，1 最靠前。 */
  severity: AttentionSeverity;
  /** 插件标识。 */
  pluginId: string;
  /** 状态值；没有状态时为 null。 */
  status: string | null;
  /** 原因值；没有原因时为 null。 */
  reason: string | null;
}

/** 五个来源接口返回的台账；未读取的权限面传空数组。 */
export interface AttentionSources {
  /** 待重启台账。 */
  restarts?: readonly PendingRestart[];
  /** 待清理台账。 */
  cleanup?: readonly PendingCleanup[];
  /** 清理已放弃的死信。 */
  deadLetters?: readonly CleanupDeadLetter[];
  /** 卸载残留报告。 */
  residue?: readonly Residue[];
  /** 插件健康列表。 */
  health?: readonly PluginHealth[];
}

/** 按待处理类型统计的数量。 */
export interface AttentionSummary {
  /** 全部可操作事项数。 */
  total: number;
  /** 待重启条目数。 */
  pendingRestarts: number;
  /** 待清理条目数。 */
  pendingCleanup: number;
  /** 清理已放弃条目数。 */
  cleanupBlocked: number;
  /** 需要关注的残留条目数。 */
  residue: number;
  /** 健康失败条目数。 */
  healthFailures: number;
}

/** 四个台账来源，用于判定插件待处理页的空态。 */
export interface AttentionLedgers {
  /** 待重启台账。 */
  restarts: readonly PendingRestart[];
  /** 待清理台账。 */
  cleanup: readonly PendingCleanup[];
  /** 清理已放弃的死信。 */
  deadLetters: readonly CleanupDeadLetter[];
  /** 卸载残留报告。 */
  residue: readonly Residue[];
}

/** 合成后的旧版本副本状态值，只用于排序与文案。 */
const STALE_BACKUP_STATUS = 'stale-backup';

/** 健康失败事项；健康状态已排除 healthy。 */
function healthItems(health: readonly PluginHealth[]): AttentionItem[] {
  return health
    .filter((entry) => entry.status !== 'healthy')
    .map((entry) => ({
      id: 'health:' + entry.pluginId,
      kind: 'health' as const,
      severity: attentionSeverity('health', entry.status),
      pluginId: entry.pluginId,
      status: entry.status,
      reason: null
    }));
}

/** 卸载残留事项；干净但留有备份目录也算一条。 */
function residueItems(residue: readonly Residue[]): AttentionItem[] {
  return residue
    .filter((entry) => entry.staleBackup || (entry.status !== 'clean' && entry.status !== 'no-load-context'))
    .map((entry) => {
      const status = entry.staleBackup && entry.status === 'clean' ? STALE_BACKUP_STATUS : entry.status;
      return {
        id: 'residue:' + entry.pluginId,
        kind: 'residue' as const,
        severity: attentionSeverity('residue', status),
        pluginId: entry.pluginId,
        status,
        reason: null
      };
    });
}

/** 待重启事项；插件标识来自待重启台账。 */
function restartItems(restarts: readonly PendingRestart[]): AttentionItem[] {
  return restarts.map((entry) => ({
    id: 'restart:' + entry.pluginId,
    kind: 'pending-restart' as const,
    severity: attentionSeverity('pending-restart', entry.reason),
    pluginId: entry.pluginId,
    status: entry.reason,
    reason: entry.reason
  }));
}

/** 待清理事项；没有状态与原因。 */
function cleanupItems(cleanup: readonly PendingCleanup[]): AttentionItem[] {
  return cleanup.map((entry) => ({
    id: 'cleanup:' + entry.pluginId,
    kind: 'pending-cleanup' as const,
    severity: attentionSeverity('pending-cleanup', null),
    pluginId: entry.pluginId,
    status: null,
    reason: null
  }));
}

/** 放弃清理的死信；自动清理已放弃，需要人工处理。 */
function cleanupBlockedItems(deadLetters: readonly CleanupDeadLetter[]): AttentionItem[] {
  return deadLetters.map((entry) => ({
    id: 'cleanup-blocked:' + entry.pluginId,
    kind: 'cleanup-blocked' as const,
    severity: attentionSeverity('cleanup-blocked', null),
    pluginId: entry.pluginId,
    status: null,
    reason: null
  }));
}

/**
 * 把五个台账合并成一份按严重度排序的待处理列表。
 *
 * 严重度相同时按插件标识排序；每一项都只来自后端已返回的证据。
 *
 * @param sources 台账数据；未读取的权限面省略
 * @returns 已排序的待处理事项
 */
export function buildAttentionItems(sources: AttentionSources): AttentionItem[] {
  return [
    ...healthItems(sources.health ?? []),
    ...residueItems(sources.residue ?? []),
    ...restartItems(sources.restarts ?? []),
    ...cleanupBlockedItems(sources.deadLetters ?? []),
    ...cleanupItems(sources.cleanup ?? [])
  ].sort((left, right) => left.severity - right.severity || left.pluginId.localeCompare(right.pluginId));
}

/**
 * 统计待处理事项数量。
 *
 * @param items 已合并的待处理事项
 * @returns 总数与分类型数量
 */
export function summarizeAttention(items: readonly Pick<AttentionItem, 'kind'>[]): AttentionSummary {
  const summary: AttentionSummary = {
    total: items.length,
    pendingRestarts: 0,
    pendingCleanup: 0,
    cleanupBlocked: 0,
    residue: 0,
    healthFailures: 0
  };
  for (const item of items) {
    switch (item.kind) {
      case 'pending-restart':
        summary.pendingRestarts += 1;
        break;
      case 'pending-cleanup':
        summary.pendingCleanup += 1;
        break;
      case 'cleanup-blocked':
        summary.cleanupBlocked += 1;
        break;
      case 'residue':
        summary.residue += 1;
        break;
      default:
        summary.healthFailures += 1;
    }
  }
  return summary;
}

/**
 * 四个台账是否都无待处理项。
 *
 * 残留报告为空不算干净：必须存在报告且逐条为 clean、没有旧版本副本，
 * 才允许显示正向空态。
 *
 * @param ledgers 四个台账
 * @returns 可以显示“全部干净”时为真
 */
export function isLedgerAttentionClear(ledgers: AttentionLedgers): boolean {
  return ledgers.restarts.length === 0
    && ledgers.cleanup.length === 0
    && ledgers.deadLetters.length === 0
    && ledgers.residue.length > 0
    && ledgers.residue.every((entry) => entry.status === 'clean' && !entry.staleBackup);
}
