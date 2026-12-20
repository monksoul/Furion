import { describe, expect, it } from 'vitest';
import { filterPlugins, type PluginFilterState } from '@/hooks/use-plugin-filters';

const filters: PluginFilterState = { q: '', state: null, source: null, slot: null, system: null };

function plugin(pluginId: string, installedAtUtc?: string | null) {
  return {
    pluginId,
    name: pluginId,
    version: '1.0.0',
    state: 'enabled' as const,
    source: 'installed' as const,
    slot: 'plugin' as const,
    shape: 'inProcess' as const,
    system: false,
    installedAtUtc,
  };
}

describe('插件安装时间排序', () => {
  it('按安装或升级时间从新到旧排列', () => {
    const rows = [
      plugin('old', '2026-01-01T00:00:00Z'),
      plugin('new', '2026-03-01T00:00:00Z'),
      plugin('middle', '2026-02-01T00:00:00Z'),
    ];

    expect(filterPlugins(rows, filters).map((row) => row.pluginId)).toEqual(['new', 'middle', 'old']);
  });

  it('时间相同时按插件标识排列，缺少时间的条目排在末尾', () => {
    const rows = [
      plugin('zeta', '2026-02-01T00:00:00Z'),
      plugin('alpha', '2026-02-01T00:00:00Z'),
      plugin('missing'),
      plugin('newest', '2026-03-01T00:00:00Z'),
    ];

    expect(filterPlugins(rows, filters).map((row) => row.pluginId)).toEqual(['newest', 'alpha', 'zeta', 'missing']);
  });
});
