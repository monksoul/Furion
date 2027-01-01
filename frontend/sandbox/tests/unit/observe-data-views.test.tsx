import type { ReactNode } from 'react';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { LayerProvider } from '@astryxdesign/core/Layer';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { LogsView } from '@/components/observe/LogsView';
import { DiscoveryView } from '@/components/observe/DiscoveryView';
import { OBSERVABILITY_LEVELS } from '@/lib/observability';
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

function logPage(overrides: Partial<Record<string, unknown>> = {}) {
  return {
    items: [
      {
        timestampUtc: NOW_UTC,
        level: 'warning',
        category: 'Demo.Category',
        message: '示例日志',
        exception: '完整异常文本',
      },
    ],
    total: 1,
    page: 1,
    pageSize: 20,
    ...overrides,
  };
}

function discoveryBody(overrides: Partial<Record<string, unknown>> = {}) {
  return {
    summary: { total: 1, active: 0, superseded: 0, failed: 1, generatedAtUtc: NOW_UTC },
    items: [
      {
        pluginId: 'demo',
        family: 'demo',
        contractTypeName: null,
        implementationTypeName: 'Demo.Impl',
        sourceAssembly: 'Demo',
        declarationKind: 'module',
        status: 'failed',
        failureCode: 'demo.contract.failed',
        timestampUtc: NOW_UTC,
      },
    ],
    ...overrides,
  };
}

describe('日志视图', () => {
  beforeEach(() => {
    applyTestTokens();
    queryState.params = new URLSearchParams('level=trace');
    window.history.replaceState({}, '', '/zh-CN/observe/?view=logs');
    signIn();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('事件与日志共用同一级别清单', () => {
    expect([...OBSERVABILITY_LEVELS]).toEqual([
      'trace',
      'debug',
      'information',
      'warning',
      'error',
      'critical',
      'none',
    ]);
  });

  it('首屏加载显示骨架', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(() => new Promise<Response>(() => {})),
    );
    renderObserve(<LogsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.common.loading)).toBeInTheDocument();
    expect(screen.queryByRole('table')).toBeNull();
  });

  it('请求失败显示可重试错误并在重试时重发请求', async () => {
    const requested = stubApi([
      { path: '/observability/logs', body: { code: 'test.failure', detail: 'logs unavailable' }, status: 500 },
    ]);
    renderObserve(<LogsView locale="zh-CN" />);

    expect(await screen.findByRole('alert')).toBeInTheDocument();
    const before = requested.filter((url) => url.includes('/observability/logs')).length;
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.retry }));
    await waitFor(() =>
      expect(requested.filter((url) => url.includes('/observability/logs')).length).toBeGreaterThan(before),
    );
  });

  it('没有日志时显示日志空态', async () => {
    stubApi([{ path: '/observability/logs', body: logPage({ items: [], total: 0 }) }]);
    renderObserve(<LogsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.observe.noLogs)).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.noLogsDescription)).toBeInTheDocument();
  });

  it('级别筛选显示 trace，表格显示异常完整文本与脱敏边界提示', async () => {
    stubApi([{ path: '/observability/logs', body: logPage() }]);
    renderObserve(<LogsView locale="zh-CN" />);

    const levelSelect = await screen.findByRole('combobox', { name: zhCN.observe.filterLevel });
    expect(levelSelect.textContent).toContain(zhCN.observe.levelTrace);
    expect(await screen.findByText('示例日志')).toBeInTheDocument();
    expect(screen.getByText('Demo.Category')).toBeInTheDocument();
    expect(screen.getByText('完整异常文本')).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.logExceptionHint)).toBeInTheDocument();
  });

  it('详情对话框显示完整异常并重复脱敏边界提示', async () => {
    stubApi([{ path: '/observability/logs', body: logPage() }]);
    renderObserve(<LogsView locale="zh-CN" />);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.common.details }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('完整异常文本')).toBeInTheDocument();
    expect(within(dialog).getByText(zhCN.observe.logExceptionHint)).toBeInTheDocument();
    expect(screen.getAllByText(zhCN.observe.logExceptionHint).length).toBeGreaterThanOrEqual(2);
  });

  it('超过一页时显示分页，翻页把页码写入地址', async () => {
    stubApi([{ path: '/observability/logs', body: logPage({ total: 45 }) }]);
    renderObserve(<LogsView locale="zh-CN" />);

    await screen.findByText('示例日志');
    await userEvent.click(screen.getByRole('button', { name: 'Go to next page' }));
    expect(window.location.search).toContain('page=2');
  });
});

describe('发现视图', () => {
  beforeEach(() => {
    applyTestTokens();
    queryState.params = new URLSearchParams();
    window.history.replaceState({}, '', '/zh-CN/observe/?view=discovery');
    signIn({ pluginsView: false });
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
    renderObserve(<DiscoveryView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.common.loading)).toBeInTheDocument();
    expect(screen.queryByRole('table')).toBeNull();
  });

  it('显示四项汇总、20 条上限说明与副本失败码', async () => {
    stubApi([{ path: '/observability/discovery', body: discoveryBody() }]);
    renderObserve(<DiscoveryView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.observe.summaryTotal)).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.summaryActive)).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.summarySuperseded)).toBeInTheDocument();
    expect(screen.getAllByText(zhCN.observe.failed).length).toBeGreaterThan(0);
    expect(screen.getByText(zhCN.observe.discoveryScopeHint)).toBeInTheDocument();
    expect(await screen.findByText('demo.contract.failed')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.observe.failureCode })).toBeInTheDocument();
  });

  it('不做客户端分页', async () => {
    stubApi([{ path: '/observability/discovery', body: discoveryBody() }]);
    renderObserve(<DiscoveryView locale="zh-CN" />);

    await screen.findByText('demo.contract.failed');
    expect(screen.queryByRole('button', { name: 'Go to next page' })).toBeNull();
    expect(screen.queryByText(zhCN.common.pagination)).toBeNull();
  });

  it('没有记录时保留汇总并显示发现空态', async () => {
    stubApi([
      {
        path: '/observability/discovery',
        body: { summary: { total: 0, active: 0, superseded: 0, failed: 0, generatedAtUtc: NOW_UTC }, items: [] },
      },
    ]);
    renderObserve(<DiscoveryView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.observe.noDiscovery)).toBeInTheDocument();
    expect(screen.getByText(zhCN.observe.summaryTotal)).toBeInTheDocument();
  });

  it('请求失败显示可重试错误并在重试时重发请求', async () => {
    const requested = stubApi([
      {
        path: '/observability/discovery',
        body: { code: 'test.failure', detail: 'discovery unavailable' },
        status: 500,
      },
    ]);
    renderObserve(<DiscoveryView locale="zh-CN" />);

    expect(await screen.findByRole('alert')).toBeInTheDocument();
    const before = requested.filter((url) => url.includes('/observability/discovery')).length;
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.retry }));
    await waitFor(() =>
      expect(requested.filter((url) => url.includes('/observability/discovery')).length).toBeGreaterThan(before),
    );
  });
});
