import { PREFERENCE_KEYS } from '@/lib/constants';

/** 最近使用命令最多保留的数量。 */
export const RECENT_COMMAND_LIMIT = 6;

/**
 * 读取最近使用过的命令标识
 *
 * 存储不可用或内容损坏时返回空数组，命令面板照常打开。
 *
 * @returns 命令标识数组；没有记录时为空数组
 */
export function readRecentCommands(): string[] {
  try {
    const raw = window.localStorage.getItem(PREFERENCE_KEYS.recentCommands);
    if (raw === null) return [];
    const parsed: unknown = JSON.parse(raw);
    return Array.isArray(parsed) ? parsed.filter((value): value is string => typeof value === 'string').slice(0, RECENT_COMMAND_LIMIT) : [];
  } catch {
    return [];
  }
}

/**
 * 记录最近使用过的命令标识
 *
 * 存储失败时忽略：最近命令只是便利功能，不影响命令执行。
 *
 * @param ids 命令标识，最多保留 {@link RECENT_COMMAND_LIMIT} 个
 */
export function writeRecentCommands(ids: string[]): void {
  try {
    window.localStorage.setItem(PREFERENCE_KEYS.recentCommands, JSON.stringify(ids.slice(0, RECENT_COMMAND_LIMIT)));
  } catch {
    // 最近命令只是便利功能，存储失败时忽略。
  }
}

/**
 * 把刚执行的命令放到最近列表最前面
 *
 * @param ids 当前最近列表
 * @param id 刚执行的命令标识
 * @returns 去重并截断后的最近列表
 */
export function rememberCommand(ids: string[], id: string): string[] {
  return [id, ...ids.filter((entry) => entry !== id)].slice(0, RECENT_COMMAND_LIMIT);
}
