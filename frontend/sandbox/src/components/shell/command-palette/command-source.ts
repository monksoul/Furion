import type { SearchSource } from '@astryxdesign/core/Typeahead';
import type { PaletteCommand } from '@/components/shell/command-palette/commands';

/** 最近使用条目在搜索结果里的 id 前缀 */
export const RECENT_ID_PREFIX = 'recent:';

/** 命令搜索源输入 */
export interface CommandSourceInput {
  /** 已按最近使用与分组排序的命令 */
  ordered: PaletteCommand[];
  /** 命令标识到命令对象的映射 */
  commandById: Map<string, PaletteCommand>;
  /** 最近使用的命令标识 */
  recent: string[];
  /** 最近使用分组名 */
  recentGroup: string;
}

/** 给命令排序 */
export function orderCommands(
  commands: PaletteCommand[],
  recent: string[],
  groupOrder: readonly string[],
): PaletteCommand[] {
  const order = new Map(groupOrder.map((group, index) => [group, index]));
  return [...commands].sort((left, right) => {
    const leftRecent = recent.indexOf(left.id);
    const rightRecent = recent.indexOf(right.id);
    if (leftRecent >= 0 || rightRecent >= 0) {
      if (leftRecent < 0) return 1;
      if (rightRecent < 0) return -1;
      return leftRecent - rightRecent;
    }
    const byGroup =
      (order.get(left.auxiliaryData?.group ?? '') ?? 9) - (order.get(right.auxiliaryData?.group ?? '') ?? 9);
    return byGroup !== 0 ? byGroup : left.label.localeCompare(right.label);
  });
}

/** 按搜索词过滤命令 */
export function searchCommands(ordered: PaletteCommand[], query: string): PaletteCommand[] {
  const text = query.trim().toLowerCase();
  if (text.length === 0) return ordered;
  return ordered.filter((command) => {
    const data = command.auxiliaryData;
    return (
      command.label.toLowerCase().includes(text) ||
      (data?.description?.toLowerCase().includes(text) ?? false) ||
      (data?.keywords.some((keyword) => keyword.toLowerCase().includes(text)) ?? false)
    );
  });
}

/** 创建命令面板的搜索源 */
export function createCommandSource({
  ordered,
  commandById,
  recent,
  recentGroup,
}: CommandSourceInput): SearchSource<PaletteCommand> {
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
    search: (query) => searchCommands(ordered, query),
  };
}
