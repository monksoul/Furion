'use client';

import { useMemo, useRef, useState, type RefObject } from 'react';
import { useTranslations } from 'next-intl';
import { writeQuery } from '@/lib/query';
import { useFocusSearch } from '@/hooks/use-focus-search';
import type { SettingsEntry } from '@/lib/api/schemas';
import {
  buildRows,
  collectSections,
  filterBySearch,
  filterBySection,
  groupBySection,
  type ConfigRow,
  type ConfigGroup
} from '@/components/runtime/config/config-model';

/** 配置页的节筛选与键搜索状态。 */
export interface ConfigSectionsState {
  /** 地址里的节名；null 表示全部配置。 */
  section: string | null;
  /** 节选择器选项，含「全部配置」与深链里的未知节。 */
  sectionOptions: Array<{ value: string; label: string }>;
  /** 切换节筛选并同步地址。 */
  selectSection: (value: string) => void;
  /** 搜索框当前的键名搜索词。 */
  keySearch: string;
  /** 更新键名搜索词。 */
  setKeySearch: (value: string) => void;
  /** 搜索框引用，供 `/` 快捷键聚焦。 */
  searchRef: RefObject<HTMLInputElement | null>;
  /** 节与搜索过滤后的条目。 */
  filteredEntries: SettingsEntry[];
  /** 表格与列表行。 */
  rows: ConfigRow[];
  /** 按顶层节分组后的行；选中节时只有一个分组。 */
  groups: ConfigGroup[];
  /** 当前节是否含机密项。 */
  hasSecrets: boolean;
}

/**
 * 配置页的节筛选与键搜索
 *
 * 调用方按当前节请求配置（未选节时请求全部）。已出现过的节会保留在选项里，
 * 切换节不会让选择器丢项；深链里的未知节仍作为选项显示。
 *
 * @param entries 当前请求返回的配置条目；加载完成前为 undefined
 * @param section 地址里的当前节；null 表示全部配置
 * @returns 节、搜索与过滤结果
 */
export function useConfigSections(entries: SettingsEntry[] | undefined, section: string | null): ConfigSectionsState {
  const t = useTranslations('runtime');
  const [keySearch, setKeySearch] = useState('');
  const searchRef = useRef<HTMLInputElement>(null);
  useFocusSearch(searchRef);
  // 只请求当前节时，选项仍保留其他出现过的节，选择器条目保持稳定。
  const knownSectionsRef = useRef(new Set<string>());

  const sections = useMemo(() => {
    for (const value of collectSections(entries ?? [])) knownSectionsRef.current.add(value);
    return Array.from(knownSectionsRef.current).sort((left, right) => left.localeCompare(right));
  }, [entries]);

  const sectionOptions = useMemo(() => {
    const options = [
      { value: '', label: t('allSections') },
      ...sections.map((value) => ({ value, label: value }))
    ];
    if (section !== null && !sections.some((value) => value.toLowerCase() === section.toLowerCase())) {
      options.push({ value: section, label: section });
    }
    return options;
  }, [section, sections, t]);

  const sectionEntries = useMemo(() => filterBySection(entries ?? [], section), [entries, section]);
  const filteredEntries = useMemo(() => filterBySearch(sectionEntries, keySearch), [keySearch, sectionEntries]);
  const rows = useMemo(() => buildRows(filteredEntries), [filteredEntries]);
  // 选中节时只保留一个分组，分组名取地址里的节，键名搜索仍在组内过滤。
  const groups = useMemo<ConfigGroup[]>(
    () => section === null
      ? groupBySection(filteredEntries)
      : filteredEntries.length === 0 ? [] : [{ section, rows: buildRows(filteredEntries) }],
    [filteredEntries, section]
  );
  const hasSecrets = sectionEntries.some((entry) => entry.isSecret);

  /** 切换节：写地址查询串并清掉可能残留的页码。 */
  const selectSection = (value: string): void => {
    writeQuery((next) => {
      if (value.length > 0) next.set('section', value);
      else next.delete('section');
      next.delete('page');
    }, 'replace');
  };

  return {
    section,
    sectionOptions,
    selectSection,
    keySearch,
    setKeySearch,
    searchRef,
    filteredEntries,
    rows,
    groups,
    hasSecrets
  };
}
