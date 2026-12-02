import { tryPrettyJson } from '@/lib/format';

/**
 * 事件与日志的级别筛选值
 *
 * 顺序与后端 LogLevel 一致
 */
export const OBSERVABILITY_LEVELS = ['trace', 'debug', 'information', 'warning', 'error', 'critical'] as const;

/** 级别筛选下拉选项 */
export interface LevelFilterOption {
  /** 选项值；空串为全部级别 */
  value: string;
  /** 选项文案，已按当前语言翻译 */
  label: string;
}

/**
 * 构造级别筛选选项
 *
 * @param allLabel 全部级别的文案
 * @param labelOf 级别到本地文案的映射
 * @returns 含全部级别与六个后端级别的选项
 */
export function levelFilterOptions(allLabel: string, labelOf: (level: string) => string): LevelFilterOption[] {
  return [
    { value: '', label: allLabel },
    ...OBSERVABILITY_LEVELS.map((level) => ({ value: level, label: labelOf(level) }))
  ];
}

/** 宿主自身事件的发布者标识 */
export const BRAIN_PUBLISHER_ID = 'furion';

/** 事件行插件列的两个标识 */
export interface EventPluginIdentity {
  /** 行内主标识，目标插件优先；为空是宿主自身事件 */
  primary: string | null;
  /** 与主标识不同的发布者，相同时为 null */
  publisher: string | null;
}

/**
 * 解析事件行的插件列
 *
 * 目标插件为主，发布者单列；传入宿主文案时把 `furion` 显示为宿主
 *
 * @param publisherId 发布者插件标识
 * @param targetId 事件指向的插件标识
 * @param hostLabel 宿主范围文案，省略时保留原始标识
 * @returns 主标识与需要单列的发布者
 */
export function eventPluginIdentity(
  publisherId: string | null | undefined,
  targetId: string | null | undefined,
  hostLabel?: string
): EventPluginIdentity {
  const mapId = (id: string | null): string | null => (id === BRAIN_PUBLISHER_ID && hostLabel !== undefined ? hostLabel : id);
  const target = mapId(targetId ?? null);
  const publisher = mapId(publisherId ?? null);
  return {
    primary: target ?? publisher,
    publisher: target !== null && publisher !== null && target !== publisher ? publisher : null
  };
}

/** 事件负载的展示方式 */
export interface EventPayloadDisplay {
  /** 展示文本，空负载为 null */
  text: string | null;
  /** 是否按 JSON 高亮，false 时按纯文本 */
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

/**
 * 整理事件负载的展示方式
 *
 * 解析失败时保留原文并按纯文本展示
 *
 * @param data 后端返回的负载字符串
 * @returns 展示文本与是否 JSON
 */
export function eventPayloadDisplay(data: string | null | undefined): EventPayloadDisplay {
  const text = tryPrettyJson(data);
  return { text, isJson: text !== null && isJsonText(data) };
}

/** 系统减少动效偏好查询 */
export const REDUCED_MOTION_QUERY = '(prefers-reduced-motion: reduce)';
