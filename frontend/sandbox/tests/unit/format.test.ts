import { describe, expect, it } from 'vitest';
import {
  formatDateTime,
  formatDuration,
  formatNumber,
  safeExternalUrl,
  safeSitePath,
  tryPrettyJson,
} from '@/lib/format';

describe('格式化工具', () => {
  it('格式化时间时使用 Intl，而不是直接输出 ISO 串', () => {
    const value = formatDateTime('2026-01-02T03:04:05Z', 'en');
    expect(value).toContain('2026');
    expect(value).not.toContain('T03:04:05Z');
  });

  it('非法时间返回破折号', () => {
    expect(formatDateTime('not-a-date', 'en')).toBe('—');
  });

  it('按可读单位格式化时长', () => {
    expect(formatDuration(1500, 'en')).toContain('1.5');
    expect(formatDuration(0, 'en')).toContain('ms');
  });

  it('按当前语言格式化数字', () => {
    expect(formatNumber(1234, 'en')).toBe('1,234');
    expect(formatNumber(Number.NaN, 'en')).toBe('—');
  });

  it('只接受绝对 HTTP(S) 地址', () => {
    expect(safeExternalUrl('https://example.com/a')).toBe('https://example.com/a');
    expect(safeExternalUrl('javascript:alert(1)')).toBeNull();
    expect(safeExternalUrl('/relative')).toBeNull();
    expect(safeExternalUrl(null)).toBeNull();
  });

  it('站内路径拒绝反斜杠与协议相对形式', () => {
    expect(safeSitePath('/furion/demo/')).toBe('/furion/demo/');
    expect(safeSitePath('//evil.com')).toBeNull();
    expect(safeSitePath('/\\evil.com')).toBeNull();
    expect(safeSitePath('/furion/demo?a=1')).toBe('/furion/demo?a=1');
    expect(safeSitePath('/furion/demo\npath')).toBeNull();
  });

  it('格式化 JSON 负载，非法 JSON 原样返回', () => {
    expect(tryPrettyJson('{"a":1}')).toContain('\n');
    expect(tryPrettyJson('plain')).toBe('plain');
    expect(tryPrettyJson(null)).toBeNull();
  });
});
