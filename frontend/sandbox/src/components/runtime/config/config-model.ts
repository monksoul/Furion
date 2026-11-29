import type { SettingsEntry } from '@/lib/api/schemas';

/**
 * 配置行
 *
 * 同一键可能由多个提供程序各登记一条，行标识带上提供程序与序号，表格与列表使用稳定键。
 */
export interface ConfigRow extends Record<string, unknown> {
  /** 行标识，表格与列表的稳定键。 */
  id: string;
  /** 配置键全路径。 */
  key: string;
  /** 当前值；机密项恒为空。 */
  value: string | null;
  /** 提供程序名。 */
  provider: string;
  /** 是否为机密项。 */
  isSecret: boolean;
  /** 原始条目，写入对话框使用。 */
  entry: SettingsEntry;
}

/**
 * 取配置键的顶层节名
 *
 * 配置键形如 `Furion:Observability:Enabled`，取第一个冒号前的部分。
 *
 * @param key 配置键全路径
 * @returns 顶层节名；没有冒号时返回整个键
 */
export function sectionOf(key: string): string {
  const index = key.indexOf(':');
  return index > 0 ? key.slice(0, index) : key;
}

/**
 * 判断配置键是否属于指定节
 *
 * 与宿主的节匹配规则相同：键等于节名或以 `节名:` 开头，大小写不敏感。
 *
 * @param key 配置键全路径
 * @param section 节名
 * @returns 属于该节时为真
 */
export function isInSection(key: string, section: string): boolean {
  const normalizedKey = key.toLowerCase();
  const normalizedSection = section.toLowerCase();
  return normalizedKey === normalizedSection || normalizedKey.startsWith(normalizedSection + ':');
}

/**
 * 按节筛选配置条目
 *
 * @param entries 全部条目
 * @param section 节名；null 表示全部配置
 * @returns 属于该节的条目
 */
export function filterBySection(entries: readonly SettingsEntry[], section: string | null): SettingsEntry[] {
  return section === null ? [...entries] : entries.filter((entry) => isInSection(entry.key, section));
}

/**
 * 按键名搜索配置条目
 *
 * @param entries 待搜索的条目
 * @param search 搜索词；首尾空白忽略，空串表示不限
 * @returns 键名包含搜索词的条目
 */
export function filterBySearch(entries: readonly SettingsEntry[], search: string): SettingsEntry[] {
  const needle = search.trim().toLowerCase();
  return needle.length === 0 ? [...entries] : entries.filter((entry) => entry.key.toLowerCase().includes(needle));
}

/**
 * 收集配置里出现过的节名
 *
 * @param entries 全部条目
 * @returns 去重并按字母排序的节名
 */
export function collectSections(entries: readonly SettingsEntry[]): string[] {
  const found = new Set<string>();
  for (const entry of entries) found.add(sectionOf(entry.key));
  return Array.from(found).sort((left, right) => left.localeCompare(right));
}

/**
 * 把条目转成表格行
 *
 * @param entries 已筛选的条目
 * @returns 带稳定行标识的表格行
 */
export function buildRows(entries: readonly SettingsEntry[]): ConfigRow[] {
  return entries.map((entry, index) => ({
    id: entry.provider + '\u0000' + entry.key + '\u0000' + index,
    key: entry.key,
    value: entry.value,
    provider: entry.provider,
    isSecret: entry.isSecret,
    entry
  }));
}

/** 按顶层节分组的配置。 */
export interface ConfigGroup {
  /** 分组名，取配置键的顶层节。 */
  section: string;
  /** 该组的表格行。 */
  rows: ConfigRow[];
}

/**
 * 按顶层节把条目分组
 *
 * 分组顺序按节名排序，组内保持后端返回顺序；同一键可能来自多个提供程序，
 * 行标识由 {@link buildRows} 保证唯一。
 *
 * @param entries 已按节与搜索筛选的条目
 * @returns 按节名排序的分组
 */
export function groupBySection(entries: readonly SettingsEntry[]): ConfigGroup[] {
  const buckets = new Map<string, SettingsEntry[]>();
  for (const entry of entries) {
    const section = sectionOf(entry.key);
    const bucket = buckets.get(section);
    if (bucket === undefined) buckets.set(section, [entry]);
    else bucket.push(entry);
  }
  return Array.from(buckets.entries())
    .sort(([left], [right]) => left.localeCompare(right))
    .map(([section, groupEntries]) => ({ section, rows: buildRows(groupEntries) }));
}
