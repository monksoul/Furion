import type { SettingsEntry } from '@/lib/api/schemas';

/** 配置行 */
export interface ConfigRow extends Record<string, unknown> {
  /** 行标识，表格与列表的稳定键 */
  id: string;
  /** 配置键全路径 */
  key: string;
  /** 当前值，机密项恒为空 */
  value: string | null;
  /** 提供程序名 */
  provider: string;
  /** 是否为机密项 */
  isSecret: boolean;
  /** 原始条目 */
  entry: SettingsEntry;
}

/** 取配置键的顶层节名 */
export function sectionOf(key: string): string {
  const index = key.indexOf(':');
  return index > 0 ? key.slice(0, index) : key;
}

/** 配置键是否属于指定节，大小写不敏感 */
export function isInSection(key: string, section: string): boolean {
  const normalizedKey = key.toLowerCase();
  const normalizedSection = section.toLowerCase();
  return normalizedKey === normalizedSection || normalizedKey.startsWith(normalizedSection + ':');
}

/** 按节筛选配置条目 */
export function filterBySection(entries: readonly SettingsEntry[], section: string | null): SettingsEntry[] {
  return section === null ? [...entries] : entries.filter((entry) => isInSection(entry.key, section));
}

/** 按键名搜索配置条目 */
export function filterBySearch(entries: readonly SettingsEntry[], search: string): SettingsEntry[] {
  const needle = search.trim().toLowerCase();
  return needle.length === 0 ? [...entries] : entries.filter((entry) => entry.key.toLowerCase().includes(needle));
}

/** 收集配置里出现过的节名 */
export function collectSections(entries: readonly SettingsEntry[]): string[] {
  const found = new Set<string>();
  for (const entry of entries) found.add(sectionOf(entry.key));
  return Array.from(found).sort((left, right) => left.localeCompare(right));
}

/** 把配置条目转成表格行 */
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

/** 按顶层节分组的配置 */
export interface ConfigGroup {
  /** 分组名，取配置键的顶层节 */
  section: string;
  /** 该组的表格行 */
  rows: ConfigRow[];
}

/** 按顶层节把配置条目分组 */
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
