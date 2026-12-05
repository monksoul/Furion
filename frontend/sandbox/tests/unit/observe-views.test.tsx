import type { ReactNode } from 'react';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { LayerProvider } from '@astryxdesign/core/Layer';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { EventsView } from '@/components/observe/EventsView';
import { applyTestTokens, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});

function renderObserve(ui: ReactNode) {
  return render(
    <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
      <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
        <LayerProvider>{ui}</LayerProvider>
      </SWRConfig>
    </NextIntlClientProvider>,
  );
}

const NOW_UTC = '2026-01-02T03:04:05Z';

function eventPage(overrides: Partial<Record<string, unknown>> = {}) {
  return {
    items: [
      {
        timestampUtc: NOW_UTC,
        pluginId: 'demo',
        targetPluginId: null,
        eventType: 'Demo.Event',
        level: 'information',
        message: '示例事件',
        data: null,
      },
    ],
    total: 1,
    page: 1,
    pageSize: 20,
    plugins: ['demo', 'furion'],
    captureEnabled: true,
    ...overrides,
  };
}

describe('事件视图', () => {
  beforeEach(() => {
    applyTestTokens();
    queryState.params = new URLSearchParams();
    window.history.replaceState({}, '', '/zh-CN/observe/');
    signIn({ settingsView: false });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('首屏加载显示骨架', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(() => new Promise<Response>(() => {})),
    );
    renderObserve(<EventsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.common.loading)).toBeInTheDocument();
    expect(screen.getAllByRole('status').some((element) => element.getAttribute('aria-busy') === 'true')).toBe(true);
    expect(screen.queryByRole('table')).toBeNull();
  });

  it('请求失败显示可重试错误并在重试时重发请求', async () => {
    const requested = stubApi([
      { path: '/observability/events', body: { code: 'test.failure', detail: 'events unavailable' }, status: 500 },
    ]);
    renderObserve(<EventsView locale="zh-CN" />);

    expect(await screen.findByRole('alert')).toBeInTheDocument();
    const before = requested.filter((url) => url.includes('/observability/events')).length;
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.retry }));
    await waitFor(() =>
      expect(requested.filter((url) => url.includes('/observability/events')).length).toBeGreaterThan(before),
    );
  });

  it('没有事件且采集开启时显示事件空态', async () => {
    stubApi([{ path: '/observability/events', body: eventPage({ items: [], total: 0 }) }]);
    renderObserve(<EventsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.observe.noEvents)).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.noEventsDescription)).toBeInTheDocument();
  });

  it('采集关闭时显示采集关闭空态与插件筛选说明', async () => {
    stubApi([
      { path: '/observability/events', body: eventPage({ items: [], total: 0, plugins: [], captureEnabled: false }) },
    ]);
    renderObserve(<EventsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.observe.noEventsCaptureDisabled)).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.noEventsCaptureDisabledDescription)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.observe.noEvents)).toBeNull();
    expect(screen.getByText(zhCN.observe.filterPluginHint)).toBeInTheDocument();
  });

  it('采集关闭但仍有旧记录时显示提示条且旧记录仍可读', async () => {
    stubApi([{ path: '/observability/events', body: eventPage({ captureEnabled: false }) }]);
    renderObserve(<EventsView locale="zh-CN" />);

    expect(await screen.findByText('示例事件')).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.noEventsCaptureDisabled)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.observe.noEvents)).toBeNull();
  });

  it('事件行以目标插件为主、发布者作次要说明', async () => {
    stubApi([
      {
        path: '/observability/events',
        body: eventPage({
          items: [
            {
              timestampUtc: NOW_UTC,
              pluginId: 'furion',
              targetPluginId: 'demo',
              eventType: 'Demo.Plugin.Unloaded',
              level: 'information',
              message: '生命周期事件',
              data: null,
            },
            {
              timestampUtc: NOW_UTC,
              pluginId: 'solo',
              targetPluginId: null,
              eventType: 'Demo.Plugin.Observed',
              level: 'information',
              message: '普通事件',
              data: null,
            },
          ],
          total: 2,
          plugins: ['demo', 'furion', 'solo'],
        }),
      },
    ]);
    renderObserve(<EventsView locale="zh-CN" />);

    expect(await screen.findByText('生命周期事件')).toBeInTheDocument();
    const table = screen.getByRole('table');
    expect(within(table).getByText('demo')).toBeInTheDocument();
    expect(within(table).getByText(zhCN.observe.eventPublisher + ': ' + zhCN.common.hostScope)).toBeInTheDocument();
    expect(within(table).queryByText(zhCN.observe.eventPublisher + ': furion')).toBeNull();
    expect(within(table).getByText('solo')).toBeInTheDocument();
    expect(within(table).getAllByText(/^发布者: /)).toHaveLength(1);
  });

  it('级别筛选含 trace 并显示为跟踪', async () => {
    queryState.params = new URLSearchParams('level=trace');
    stubApi([{ path: '/observability/events', body: eventPage() }]);
    renderObserve(<EventsView locale="zh-CN" />);

    const levelSelect = await screen.findByRole('combobox', { name: zhCN.observe.filterLevel });
    expect(levelSelect.textContent).toContain(zhCN.observe.levelTrace);
  });

  it('事件类型过滤写回地址查询串', async () => {
    stubApi([{ path: '/observability/events', body: eventPage() }]);
    renderObserve(<EventsView locale="zh-CN" />);

    await userEvent.type(await screen.findByLabelText(zhCN.observe.filterEventType), 'Demo.Custom');
    await waitFor(() => expect(window.location.search).toContain('eventType=Demo.Custom'));
  });

  it('超过一页时显示分页，翻页可用键盘激活并把页码写入地址', async () => {
    stubApi([{ path: '/observability/events', body: eventPage({ total: 45 }) }]);
    renderObserve(<EventsView locale="zh-CN" />);

    await screen.findByText('示例事件');
    const next = screen.getByRole('button', { name: 'Go to next page' });
    next.focus();
    expect(next).toHaveFocus();
    await userEvent.keyboard('{Enter}');
    expect(window.location.search).toContain('page=2');
  });

  it('负载不是合法 JSON 时降级为纯文本并给出说明', async () => {
    stubApi([
      {
        path: '/observability/events',
        body: eventPage({
          items: [
            {
              timestampUtc: NOW_UTC,
              pluginId: 'demo',
              targetPluginId: null,
              eventType: 'Demo.Broken',
              level: 'information',
              message: '坏负载事件',
              data: '{"broken": ',
            },
          ],
        }),
      },
    ]);
    renderObserve(<EventsView locale="zh-CN" />);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.common.details }));
    expect(await screen.findByText(zhCN.observe.eventDataPlainText)).toBeInTheDocument();
    expect(document.body.textContent).toContain('{"broken": ');
  });

  it('合法负载按 JSON 展示且不显示纯文本说明', async () => {
    stubApi([
      {
        path: '/observability/events',
        body: eventPage({
          items: [
            {
              timestampUtc: NOW_UTC,
              pluginId: 'demo',
              targetPluginId: null,
              eventType: 'Demo.Ok',
              level: 'information',
              message: '正常负载事件',
              data: '{"ok":true}',
            },
          ],
        }),
      },
    ]);
    renderObserve(<EventsView locale="zh-CN" />);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.common.details }));
    expect(await screen.findByText(zhCN.observe.eventData)).toBeInTheDocument();
    expect(document.body.textContent).toContain('"ok": true');
    expect(screen.queryByText(zhCN.observe.eventDataPlainText)).toBeNull();
  });
});
