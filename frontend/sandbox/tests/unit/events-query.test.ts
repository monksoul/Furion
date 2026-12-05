import { describe, expect, it } from 'vitest';
import { apiKeys } from '@/lib/api/hooks';

describe('事件查询参数', () => {
  it('eventType 进入查询串并按全名编码', () => {
    expect(apiKeys.events('demo', 'warning', 'Furion.Sandbox.Plugin Loaded', 2)).toBe(
      '/observability/events?pluginId=demo&level=warning&eventType=Furion.Sandbox.Plugin+Loaded&page=2',
    );
  });

  it('清空 eventType 后查询串不再携带该参数', () => {
    expect(apiKeys.events(null, null, null, 1)).toBe('/observability/events');
    expect(apiKeys.events('demo', 'error', null, 1)).toBe('/observability/events?pluginId=demo&level=error');
  });

  it('修改或清空事件类型产生不同的 SWR 键', () => {
    const filtered = apiKeys.events(null, null, 'Demo.Started', 1);
    const cleared = apiKeys.events(null, null, null, 1);
    const other = apiKeys.events(null, null, 'Demo.Stopped', 1);
    expect(filtered).not.toBe(cleared);
    expect(filtered).not.toBe(other);
  });

  it('只有第一页之后才携带页码，翻页产生不同的键', () => {
    const first = apiKeys.events(null, null, 'Demo.Started', 1);
    const second = apiKeys.events(null, null, 'Demo.Started', 2);
    expect(first).toBe('/observability/events?eventType=Demo.Started');
    expect(second).toBe('/observability/events?eventType=Demo.Started&page=2');
    expect(first).not.toBe(second);
  });
});
