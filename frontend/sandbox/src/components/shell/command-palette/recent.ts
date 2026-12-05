import { PREFERENCE_KEYS } from '@/lib/constants';

/** 最近使用命令最多保留的数量 */
export const RECENT_COMMAND_LIMIT = 6;

/** 读取最近使用的命令标识 */
export function readRecentCommands(): string[] {
  try {
    const raw = window.localStorage.getItem(PREFERENCE_KEYS.recentCommands);
    if (raw === null) return [];
    const parsed: unknown = JSON.parse(raw);
    return Array.isArray(parsed)
      ? parsed.filter((value): value is string => typeof value === 'string').slice(0, RECENT_COMMAND_LIMIT)
      : [];
  } catch {
    return [];
  }
}

/** 保存最近使用的命令标识 */
export function writeRecentCommands(ids: string[]): void {
  try {
    window.localStorage.setItem(PREFERENCE_KEYS.recentCommands, JSON.stringify(ids.slice(0, RECENT_COMMAND_LIMIT)));
  } catch {
    void 0;
  }
}

/** 把刚执行的命令放到最近列表最前面 */
export function rememberCommand(ids: string[], id: string): string[] {
  return [id, ...ids.filter((entry) => entry !== id)].slice(0, RECENT_COMMAND_LIMIT);
}
