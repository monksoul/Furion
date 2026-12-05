import { describe, expect, it } from 'vitest';
import { consoleHref } from '@/lib/api/base';

describe('控制台路由', () => {
  it('把尾斜杠加在查询串之前', () => {
    expect(consoleHref('/furion/', 'zh-CN', 'plugins?view=install')).toBe('/furion/zh-CN/plugins/?view=install');
    expect(consoleHref('/furion/', 'en', 'runtime?view=host&action=restart')).toBe(
      '/furion/en/runtime/?view=host&action=restart',
    );
  });

  it('保留已有尾斜杠且不重复', () => {
    expect(consoleHref('/furion/', 'zh-CN', 'plugins/')).toBe('/furion/zh-CN/plugins/');
    expect(consoleHref('/admin/', 'zh-CN', 'account')).toBe('/admin/zh-CN/account/');
  });
});
