import { tryPrettyJson } from '@/lib/format';

/** 事件与日志的级别筛选值 */
export const OBSERVABILITY_LEVELS = ['trace', 'debug', 'information', 'warning', 'error', 'critical'] as const;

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
