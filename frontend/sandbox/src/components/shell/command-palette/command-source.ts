import type { SearchSource } from '@astryxdesign/core/Typeahead';
import type { PaletteCommand } from '@/components/shell/command-palette/commands';

/** 最近使用条目在搜索结果里的 id 前缀。 */
export const RECENT_ID_PREFIX = 'recent:';

/** 命令搜索源输入。 */
export interface CommandSourceInput {
  /** 已按最近使用与分组排序的命令。 */
  ordered: PaletteCommand[];
  /** 命令标识到条目的索引。 */
  commandById: Map<string, PaletteCommand>;
  /** 最近使用的命令标识。 */
  recent: string[];
  /** 最近使用分组名，已翻译。 */
  recentGroup: string;
}

/**
 * 对命令排序：最近使用优先，其余按分组顺序与命令名
 *
 * @param commands 全部命令
 * @param recent 最近使用的命令标识，靠前表示更近
 * @param groupOrder 分组名顺序，未列出的分组成员排在最后
 * @returns 排序后的命令副本
 */
export function orderCommands(commands: PaletteCommand[], recent: string[], groupOrder: readonly string[]): PaletteCommand[] {
  const order = new Map(groupOrder.map((group, index) => [group, index]));
  return [...commands].sort((left, right) => {
    const leftRecent = recent.indexOf(left.id);
    const rightRecent = recent.indexOf(right.id);
    if (leftRecent >= 0 || rightRecent >= 0) {
      if (leftRecent < 0) return 1;
      if (rightRecent < 0) return -1;
      return leftRecent - rightRecent;
    }
    const byGroup = (order.get(left.auxiliaryData?.group ?? '') ?? 9) - (order.get(right.auxiliaryData?.group ?? '') ?? 9);
    return byGroup !== 0 ? byGroup : left.label.localeCompare(right.label);
  });
}

/**
 * 按搜索词过滤命令
 *
 * 命令名、副标题与关键词都参与匹配，大小写不敏感；空搜索词返回全部命令。
 *
 * @param ordered 排好序的命令
 * @param query 搜索词
 * @returns 匹配的命令
 */
export function searchCommands(ordered: PaletteCommand[], query: string): PaletteCommand[] {
  const text = query.trim().toLowerCase();
  if (text.length === 0) return ordered;
  return ordered.filter((command) => {
    const data = command.auxiliaryData;
    return command.label.toLowerCase().includes(text)
      || (data?.description?.toLowerCase().includes(text) ?? false)
      || (data?.keywords.some((keyword) => keyword.toLowerCase().includes(text)) ?? false);
  });
}

/**
 * 创建命令面板的搜索源
 *
 * 初始列表把最近使用的命令提到最前并归入「最近使用」分组；
 * 搜索时使用不重复的完整命令列表。
 *
 * @param input 排序结果、命令索引与最近使用记录
 * @returns 命令面板使用的搜索源
 */
export function createCommandSource({ ordered, commandById, recent, recentGroup }: CommandSourceInput): SearchSource<PaletteCommand> {
  return {
    bootstrap: () => {
      if (recent.length === 0) return ordered;
      const recentCommands = recent
        .map((id) => commandById.get(id))
        .filter((command): command is PaletteCommand => command !== undefined)
        .map((command): PaletteCommand => {
          const data = command.auxiliaryData;
          return data === undefined
            ? { ...command, id: RECENT_ID_PREFIX + command.id }
            : { ...command, id: RECENT_ID_PREFIX + command.id, auxiliaryData: { ...data, group: recentGroup } };
        });
      return [...recentCommands, ...ordered.filter((command) => !recent.includes(command.id))];
    },
    search: (query) => searchCommands(ordered, query)
  };
}
