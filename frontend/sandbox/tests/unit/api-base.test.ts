import { afterEach, describe, expect, it } from 'vitest';
import { apiUrl, getApiBase, normalizeBase, resetApiPrefix, setApiPrefix, resolveAdminBase } from '@/lib/api/base';

describe('API 基地址', () => {
  afterEach(() => {
    resetApiPrefix();
  });

  it('取不到鉴权引导数据时按页面路径推导挂载前缀', () => {
    expect(resolveAdminBase('/furion/zh-CN/plugins/', 'zh-CN')).toBe('/furion/');
    expect(resolveAdminBase('/admin/en/account/', 'en')).toBe('/admin/');
    expect(getApiBase()).toBe('/');
  });

  it('登录后采用宿主公布的 apiPrefix，并规范化前后斜杠', () => {
    setApiPrefix('furion');

    expect(getApiBase()).toBe('/furion/');
    expect(apiUrl('plugins')).toBe('/furion/plugins');
    expect(normalizeBase('/furion/')).toBe('/furion/');
  });

  it('登出后可重置为路径推导', () => {
    setApiPrefix('/custom/');
    expect(getApiBase()).toBe('/custom/');

    resetApiPrefix();

    expect(getApiBase()).toBe('/');
  });

  it('拒绝非站内绝对路径的 apiPrefix，继续使用路径推导', () => {
    for (const prefix of ['//evil.example/', 'https://evil.example/', 'a\\b', '/fur ion']) {
      setApiPrefix(prefix);
      expect(getApiBase()).toBe('/');
    }
  });
});
