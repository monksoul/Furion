import { describe, expect, it } from 'vitest';
import { pluginDisplayName, pluginNameMap } from '@/lib/observability';

describe('插件展示名称', () => {
  it('已知标识显示名称，未知标识与宿主保留原语义', () => {
    const names = pluginNameMap([
      { pluginId: 'furion-identity', name: 'Identity' },
      { pluginId: 'furion-sandbox', name: 'Furion Sandbox' },
    ]);

    expect(pluginDisplayName('furion-sandbox', names, '宿主')).toBe('Furion Sandbox');
    expect(pluginDisplayName('furion', names, '宿主')).toBe('宿主');
    expect(pluginDisplayName('unknown-plugin', names, '宿主')).toBe('unknown-plugin');
    expect(pluginDisplayName(null, names, '宿主')).toBe('宿主');
  });
});
