import { describe, expect, it } from 'vitest';
import { auditTargetDisplayName, normalizeLevelFilter, pluginDisplayName, pluginNameMap } from '@/lib/observability';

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

describe('级别筛选规范化', () => {
  it('已知级别忽略大小写与首尾空白', () => {
    expect(normalizeLevelFilter('Warning')).toBe('warning');
    expect(normalizeLevelFilter('  error ')).toBe('error');
    expect(normalizeLevelFilter('critical')).toBe('critical');
    expect(normalizeLevelFilter('None')).toBe('none');
  });

  it('空值与未知值回退为不过滤', () => {
    expect(normalizeLevelFilter(null)).toBeNull();
    expect(normalizeLevelFilter('')).toBeNull();
    expect(normalizeLevelFilter('  ')).toBeNull();
    expect(normalizeLevelFilter('99')).toBeNull();
    expect(normalizeLevelFilter('bogus')).toBeNull();
  });
});

describe('审计目标展示', () => {
  it('没有目标时统一回退宿主，有目标映射到名称', () => {
    const names = new Map([['demo', 'Demo']]);
    expect(auditTargetDisplayName(null, names, '宿主')).toBe('宿主');
    expect(auditTargetDisplayName(undefined, names, '宿主')).toBe('宿主');
    expect(auditTargetDisplayName('', names, '宿主')).toBe('宿主');
    expect(auditTargetDisplayName('host', names, '宿主')).toBe('宿主');
    expect(auditTargetDisplayName('demo', names, '宿主')).toBe('Demo');
  });
});
