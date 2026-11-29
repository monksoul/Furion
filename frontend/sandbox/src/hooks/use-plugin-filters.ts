'use client';

import { useEffect } from 'react';
import { useQueryParams, readEnum, useDebouncedValue, useUrlDraft, setQueryValue } from '@/lib/query';
import type { PluginSource, PluginSlot, PluginState } from '@/lib/api/schemas';

const STATES = ['unknown', 'installed', 'enabled', 'disabled', 'failed'] as const satisfies readonly PluginState[];
const SOURCES = ['installed', 'developer'] as const satisfies readonly PluginSource[];
const SLOTS = ['unknown', 'plugin', 'admin', 'root', 'fixed'] as const satisfies readonly PluginSlot[];

/** 插件列表的筛选条件；每项为空表示不限。 */
export interface PluginFilterState {
  /** 搜索词，匹配名称、标识与版本。 */
  q: string;
  /** 运行状态筛选。 */
  state: PluginState | null;
  /** 来源筛选。 */
  source: PluginSource | null;
  /** 挂载槽位筛选。 */
  slot: PluginSlot | null;
  /** 是否只看系统插件。 */
  system: boolean | null;
}

/**
 * 由地址承载的插件列表筛选
 *
 * 输入框使用 replace 历史，连续输入不会为每个字符写一条浏览器历史。
 * 返回值里的 `filters` 只读地址，`query` 是输入框草稿。
 */
export function usePluginFilters() {
  const params = useQueryParams();
  const urlQuery = params.get('q') ?? '';
  const [query, setQuery] = useUrlDraft('q', params);
  const debounced = useDebouncedValue(query, 250);

  useEffect(() => {
    if (urlQuery !== debounced) {
      setQueryValue('q', debounced.length > 0 ? debounced : null, 'replace');
    }
  }, [debounced, urlQuery]);

  const filters: PluginFilterState = {
    q: urlQuery,
    state: readEnum(params, 'state', STATES),
    source: readEnum(params, 'source', SOURCES),
    slot: readEnum(params, 'slot', SLOTS),
    system: params.get('system') === 'true' ? true : params.get('system') === 'false' ? false : null
  };

  return {
    filters,
    query,
    setQuery,
    setFilter: (key: 'state' | 'source' | 'slot' | 'system', value: string | null) => {
      if (key === 'system') {
        setQueryValue('system', value === 'true' ? 'true' : value === 'false' ? 'false' : null, 'replace');
        return;
      }
      setQueryValue(key, value, 'replace');
    },
    reset: () => {
      setQuery('');
      setQueryValue('q', null, 'replace');
      setQueryValue('state', null, 'replace');
      setQueryValue('source', null, 'replace');
      setQueryValue('slot', null, 'replace');
      setQueryValue('system', null, 'replace');
    }
  };
}

/** 把当前筛选应用到完整插件列表。 */
export function filterPlugins<T extends { pluginId: string; name: string; state: string; source: string; slot: string; system: boolean; version: string }>(
  items: T[],
  filters: PluginFilterState
): T[] {
  const needle = filters.q.trim().toLowerCase();
  return items.filter((plugin) => {
    if (filters.state !== null && plugin.state !== filters.state) return false;
    if (filters.source !== null && plugin.source !== filters.source) return false;
    if (filters.slot !== null && plugin.slot !== filters.slot) return false;
    if (filters.system !== null && plugin.system !== filters.system) return false;
    if (needle.length === 0) return true;
    return plugin.name.toLowerCase().includes(needle)
      || plugin.pluginId.toLowerCase().includes(needle)
      || plugin.version.toLowerCase().includes(needle);
  });
}
