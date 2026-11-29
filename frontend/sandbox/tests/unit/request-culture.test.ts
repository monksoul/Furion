import { afterEach, describe, expect, it } from 'vitest';
import { getRequestCulture, setRequestCulture } from '@/lib/api/culture';
import { apiKeys } from '@/lib/api/keys';

describe('界面语言的接口请求参数', () => {
  afterEach(() => setRequestCulture(null));

  it('插件列表与详情键带 culture 查询参数', () => {
    setRequestCulture('zh-CN');
    expect(getRequestCulture()).toBe('zh-CN');
    expect(apiKeys.pluginsFor(getRequestCulture())).toBe('/plugins?culture=zh-CN');
    expect(apiKeys.pluginFor('demo', getRequestCulture())).toBe('/plugins/demo?culture=zh-CN');
  });

  it('未初始化语言时不追加参数，交给宿主按请求头回退', () => {
    expect(getRequestCulture()).toBeNull();
    expect(apiKeys.pluginsFor(getRequestCulture())).toBe('/plugins');
    expect(apiKeys.pluginFor('demo', getRequestCulture())).toBe('/plugins/demo');
  });
});
