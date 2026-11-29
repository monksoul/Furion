import type { ReactNode } from 'react';
import { act, renderHook } from '@testing-library/react';
import { NextIntlClientProvider } from 'next-intl';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import type { SettingsEntry } from '@/lib/api/schemas';
import {
  buildRows,
  collectSections,
  filterBySearch,
  filterBySection,
  groupBySection,
  isInSection,
  sectionOf
} from '@/components/runtime/config/config-model';
import { useConfigSections } from '@/components/runtime/config/use-config-sections';

/** 地址查询串由用例控制，组件其余 query 能力保持真实实现。 */
const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});

const ENTRIES: SettingsEntry[] = [
  { key: 'Furion:PluginHost:InstallDirectory', value: 'furion-plugins', provider: 'JsonConfigurationProvider', isSecret: false },
  { key: 'Furion:Identity:SigningKey', value: null, provider: 'JsonConfigurationProvider', isSecret: true },
  { key: 'Logging:LogLevel:Default', value: 'Information', provider: 'EnvironmentVariables', isSecret: false }
];

/** 只提供文案，hook 不依赖其他 Provider。 */
function wrapper({ children }: { children: ReactNode }) {
  return <NextIntlClientProvider locale="zh-CN" messages={zhCN}>{children}</NextIntlClientProvider>;
}

describe('配置节与搜索模型', () => {
  it('取顶层节名，没有冒号时返回整个键', () => {
    expect(sectionOf('Furion:Observability:Enabled')).toBe('Furion');
    expect(sectionOf('Logging')).toBe('Logging');
    expect(sectionOf(':Leading')).toBe(':Leading');
  });

  it('节匹配大小写不敏感，且要求完整分段', () => {
    expect(isInSection('Furion:Observability:Enabled', 'furion')).toBe(true);
    expect(isInSection('Furion', 'FURION')).toBe(true);
    expect(isInSection('FurionSandbox:Extra', 'furion')).toBe(false);
    expect(isInSection('Logging:LogLevel:Default', 'Furion')).toBe(false);
  });

  it('按节筛选保持原始顺序，不修改入参', () => {
    const filtered = filterBySection(ENTRIES, 'Furion');
    expect(filtered.map((entry) => entry.key)).toEqual(['Furion:PluginHost:InstallDirectory', 'Furion:Identity:SigningKey']);
    expect(ENTRIES).toHaveLength(3);
    expect(filterBySection(ENTRIES, null)).toHaveLength(3);
  });

  it('按键名搜索忽略大小写与首尾空白', () => {
    expect(filterBySearch(ENTRIES, '  loglevel ').map((entry) => entry.key)).toEqual(['Logging:LogLevel:Default']);
    expect(filterBySearch(ENTRIES, '')).toHaveLength(3);
    expect(filterBySearch(ENTRIES, 'missing')).toHaveLength(0);
  });

  it('收集节名去重并按字母排序', () => {
    expect(collectSections(ENTRIES)).toEqual(['Furion', 'Logging']);
  });

  it('表格行标识带上提供程序、键与序号，重复键也能区分', () => {
    const duplicated: SettingsEntry[] = [
      { key: 'Furion:Host:Name', value: 'runtime', provider: 'JsonConfigurationProvider', isSecret: false },
      { key: 'Furion:Host:Name', value: 'env', provider: 'EnvironmentVariables', isSecret: false }
    ];
    const rows = buildRows(duplicated);
    expect(rows).toHaveLength(2);
    expect(rows[0]?.id).not.toBe(rows[1]?.id);
    expect(rows[0]?.id).toContain('JsonConfigurationProvider');
    expect(rows[1]?.entry.provider).toBe('EnvironmentVariables');
  });

  it('按顶层节分组，组按节名排序且组内保持原顺序', () => {
    const groups = groupBySection([
      { key: 'Logging:LogLevel:Default', value: 'Information', provider: 'EnvironmentVariables', isSecret: false },
      { key: 'Furion:B', value: '2', provider: 'JsonConfigurationProvider', isSecret: false },
      { key: 'Furion:A', value: '1', provider: 'JsonConfigurationProvider', isSecret: false },
      { key: 'Logging', value: null, provider: 'Memory', isSecret: false }
    ]);
    expect(groups.map((group) => group.section)).toEqual(['Furion', 'Logging']);
    expect(groups[0]?.rows.map((row) => row.key)).toEqual(['Furion:B', 'Furion:A']);
    expect(groups[1]?.rows.map((row) => row.key)).toEqual(['Logging:LogLevel:Default', 'Logging']);
  });

  it('没有条目时不产生分组', () => {
    expect(groupBySection([])).toEqual([]);
  });
});

describe('配置节筛选 hook', () => {
  beforeEach(() => {
    queryState.params = new URLSearchParams();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('初始不筛选，全部条目按顶层节分组返回', () => {
    const { result } = renderHook(() => useConfigSections(ENTRIES, null), { wrapper });
    expect(result.current.section).toBeNull();
    expect(result.current.filteredEntries).toHaveLength(3);
    expect(result.current.groups.map((group) => group.section)).toEqual(['Furion', 'Logging']);
    expect(result.current.groups[0]?.rows).toHaveLength(2);
    expect(result.current.sectionOptions[0]).toEqual({ value: '', label: zhCN.runtime.allSections });
    expect(result.current.hasSecrets).toBe(true);
  });

  it('按传入节筛选并保留未知节选项', () => {
    const { result } = renderHook(() => useConfigSections(ENTRIES, 'Furion'), { wrapper });
    expect(result.current.filteredEntries.map((entry) => entry.key)).toEqual([
      'Furion:PluginHost:InstallDirectory',
      'Furion:Identity:SigningKey'
    ]);
    expect(result.current.groups).toHaveLength(1);
    expect(result.current.groups[0]?.section).toBe('Furion');
    expect(result.current.hasSecrets).toBe(true);

    const unknown = renderHook(() => useConfigSections(ENTRIES, 'Unknown'), { wrapper });
    expect(unknown.result.current.filteredEntries).toHaveLength(0);
    expect(unknown.result.current.groups).toEqual([]);
    expect(unknown.result.current.sectionOptions).toContainEqual({ value: 'Unknown', label: 'Unknown' });
    expect(unknown.result.current.hasSecrets).toBe(false);
  });

  it('键名搜索叠加在节筛选之上并重算分组', () => {
    const { result } = renderHook(() => useConfigSections(ENTRIES, 'Furion'), { wrapper });
    act(() => result.current.setKeySearch('identity'));
    expect(result.current.filteredEntries.map((entry) => entry.key)).toEqual(['Furion:Identity:SigningKey']);
    expect(result.current.rows).toHaveLength(1);
    expect(result.current.groups).toHaveLength(1);
    expect(result.current.groups[0]?.rows).toHaveLength(1);
  });

  it('切换节写入地址查询串并删除页码', () => {
    const replaceState = vi.spyOn(window.history, 'replaceState');
    const { result } = renderHook(() => useConfigSections(ENTRIES, null), { wrapper });
    act(() => result.current.selectSection('Logging'));
    expect(replaceState).toHaveBeenCalled();
    const url = String(replaceState.mock.calls.at(-1)?.[2]);
    expect(url).toContain('section=Logging');
    expect(url).not.toContain('page=');

    act(() => result.current.selectSection(''));
    const cleared = String(replaceState.mock.calls.at(-1)?.[2]);
    expect(cleared).not.toContain('section=');
  });
});
