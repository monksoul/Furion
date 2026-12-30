import type { FrontendScriptItem } from '@/lib/api/schemas';
import {
  MAX_FRONTEND_SCRIPT_CONTENT_LENGTH,
  MAX_FRONTEND_SCRIPT_TITLE_LENGTH,
  MAX_FRONTEND_SCRIPTS,
  MAX_FRONTEND_SCRIPTS_TOTAL_LENGTH,
} from '@/lib/constants';

/** 单条脚本内容的校验结果 */
export type FrontendScriptItemIssue = 'empty' | 'tooLong' | null;

/** 单条脚本标题的校验结果 */
export type FrontendScriptTitleIssue = 'tooLong' | null;

/** 脚本清单整体的校验结果 */
export type FrontendScriptListIssue = 'tooMany' | 'totalTooLong' | null;

/** 校验一条脚本内容 */
export function frontendScriptItemIssue(item: FrontendScriptItem): FrontendScriptItemIssue {
  if (item.content.trim().length === 0) return 'empty';
  if (item.content.length > MAX_FRONTEND_SCRIPT_CONTENT_LENGTH) return 'tooLong';
  return null;
}

/** 校验一条脚本标题 */
export function frontendScriptTitleIssue(item: FrontendScriptItem): FrontendScriptTitleIssue {
  return (item.title?.trim().length ?? 0) > MAX_FRONTEND_SCRIPT_TITLE_LENGTH ? 'tooLong' : null;
}

/** 校验脚本清单整体 */
export function frontendScriptListIssue(items: readonly FrontendScriptItem[]): FrontendScriptListIssue {
  if (items.length > MAX_FRONTEND_SCRIPTS) return 'tooMany';
  const total = items.reduce((sum, item) => sum + item.content.length, 0);
  if (total > MAX_FRONTEND_SCRIPTS_TOTAL_LENGTH) return 'totalTooLong';
  return null;
}

/** 把清单挪动到相邻位置 */
export function moveFrontendScript<T>(items: readonly T[], index: number, delta: number): T[] {
  const target = index + delta;
  if (target < 0 || target >= items.length) return [...items];
  const next = [...items];
  const moved = next[index] as T;
  next.splice(index, 1);
  next.splice(target, 0, moved);
  return next;
}

/** 生成稳定的草稿比较文本 */
export function serializeFrontendScripts(items: readonly FrontendScriptItem[]): string {
  return JSON.stringify(
    items.map((item) => ({
      title: normalizeFrontendScriptTitle(item.title),
      targetPluginId: item.targetPluginId,
      placement: item.placement,
      content: item.content,
    })),
  );
}

/** 把草稿整理成提交体 */
export function normalizeFrontendScripts(items: readonly FrontendScriptItem[]): FrontendScriptItem[] {
  return items.map((item) => ({
    title: normalizeFrontendScriptTitle(item.title),
    targetPluginId: item.targetPluginId === null || item.targetPluginId.length === 0 ? null : item.targetPluginId,
    placement: item.placement,
    content: item.content,
  }));
}

/** 规范化脚本标题，空白标题视为空 */
function normalizeFrontendScriptTitle(title: string | null): string | null {
  if (title === null) return null;
  const trimmed = title.trim();
  return trimmed.length === 0 ? null : trimmed;
}
