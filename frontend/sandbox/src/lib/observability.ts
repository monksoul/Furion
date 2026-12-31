import { tryPrettyJson } from '@/lib/format';

/** 事件与日志的级别筛选值 */
export const OBSERVABILITY_LEVELS = ['trace', 'debug', 'information', 'warning', 'error', 'critical'] as const;

/** 把查询串里的级别规范为已知级别 */
export function normalizeLevelFilter(value: string | null): string | null {
  if (value === null) return null;
  const normalized = value.trim().toLowerCase();
  return (OBSERVABILITY_LEVELS as readonly string[]).includes(normalized) ? normalized : null;
}

/** 级别筛选下拉选项 */
export interface LevelFilterOption {
  /** 选项值 */
  value: string;
  /** 选项文案 */
  label: string;
}

/** 构造级别筛选选项 */
export function levelFilterOptions(allLabel: string, labelOf: (level: string) => string): LevelFilterOption[] {
  return [
    { value: '', label: allLabel },
    ...OBSERVABILITY_LEVELS.map((level) => ({ value: level, label: labelOf(level) })),
  ];
}

/** 宿主自身事件的发布者标识 */
export const BRAIN_PUBLISHER_ID = 'furion';

/** 宿主管理动作审计目标标识 */
export const HOST_AUDIT_TARGET = 'host';

/** 插件标识到展示名称的来源 */
export interface PluginNameSource {
  /** 插件标识 */
  pluginId: string;
  /** 插件展示名称 */
  name: string;
}

/** 构造插件标识到展示名称的映射 */
export function pluginNameMap(items: readonly PluginNameSource[] | undefined): ReadonlyMap<string, string> {
  return new Map((items ?? []).map((item) => [item.pluginId, item.name]));
}

/** 把插件标识转换为展示名称，未知标识回退为原值 */
export function pluginDisplayName(
  pluginId: string | null | undefined,
  names: ReadonlyMap<string, string> | undefined,
  hostLabel: string,
): string {
  if (pluginId === null || pluginId === undefined || pluginId.length === 0 || pluginId === BRAIN_PUBLISHER_ID) {
    return hostLabel;
  }
  return names?.get(pluginId) ?? pluginId;
}

/** 把审计目标转换为展示名称，无目标时返回空短横线 */
export function auditTargetDisplayName(
  action: string,
  target: string | null | undefined,
  names: ReadonlyMap<string, string> | undefined,
  hostLabel: string,
): string {
  if (target === null || target === undefined || target.length === 0) {
    return action.startsWith('Host.') ? hostLabel : '—';
  }
  if (target === HOST_AUDIT_TARGET || target === BRAIN_PUBLISHER_ID) return hostLabel;
  return names?.get(target) ?? target;
}

/** 事件行插件列的两个标识 */
export interface EventPluginIdentity {
  /** 行内主标识 */
  primary: string | null;
  /** 与主标识不同的发布者 */
  publisher: string | null;
}

/** 解析事件行的插件列 */
export function eventPluginIdentity(
  publisherId: string | null | undefined,
  targetId: string | null | undefined,
  hostLabel?: string,
): EventPluginIdentity {
  const mapId = (id: string | null): string | null =>
    id === BRAIN_PUBLISHER_ID && hostLabel !== undefined ? hostLabel : id;
  const target = mapId(targetId ?? null);
  const publisher = mapId(publisherId ?? null);
  return {
    primary: target ?? publisher,
    publisher: target !== null && publisher !== null && target !== publisher ? publisher : null,
  };
}

/** 事件负载的展示方式 */
export interface EventPayloadDisplay {
  /** 展示文本 */
  text: string | null;
  /** 是否按 JSON 高亮 */
  isJson: boolean;
}

/** 负载原文是否为合法 JSON */
function isJsonText(value: string | null | undefined): boolean {
  if (!value) return false;
  try {
    JSON.parse(value);
    return true;
  } catch {
    return false;
  }
}

/** 整理事件负载的展示方式 */
export function eventPayloadDisplay(data: string | null | undefined): EventPayloadDisplay {
  const text = tryPrettyJson(data);
  return { text, isJson: text !== null && isJsonText(data) };
}

/** 系统减少动效偏好查询 */
export const REDUCED_MOTION_QUERY = '(prefers-reduced-motion: reduce)';
