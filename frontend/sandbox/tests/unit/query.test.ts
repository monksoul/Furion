import { describe, expect, it } from 'vitest';
import { readEnum, readPage, withQuery } from '@/lib/query';

describe('query 解析', () => {
  it('只接受已知枚举值', () => {
    expect(readEnum(new URLSearchParams('state=enabled'), 'state', ['enabled', 'failed'])).toBe('enabled');
    expect(readEnum(new URLSearchParams('state=unknown'), 'state', ['enabled', 'failed'])).toBeNull();
    expect(readEnum(new URLSearchParams(''), 'state', ['enabled'])).toBeNull();
  });

  it('页码非法时回到第一页', () => {
    expect(readPage(new URLSearchParams('page=3'))).toBe(3);
    expect(readPage(new URLSearchParams('page=0'))).toBe(1);
    expect(readPage(new URLSearchParams('page=abc'))).toBe(1);
    expect(readPage(new URLSearchParams(''))).toBe(1);
  });

  it('按类型拼接查询串并丢弃空值', () => {
    expect(withQuery('/plugins', { q: 'demo', page: 2, empty: '', flag: false, missing: null })).toBe(
      '/plugins?q=demo&page=2',
    );
    expect(withQuery('/plugins', {})).toBe('/plugins');
  });
});
