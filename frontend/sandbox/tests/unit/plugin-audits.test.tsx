import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { AuditsView } from '@/components/plugins/AuditsView';
import { PluginsView } from '@/components/plugins/PluginsView';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

/** 地址查询串由用例控制，组件其余 query 能力保持真实实现。 */
const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});

/** 宿主审计记录样例：成功一条、异常一条，覆盖状态码与请求标识的空值。 */
const AUDITS = [
  {
    timestampUtc: '2026-01-02T03:04:05Z',
    operator: 'furion',
    action: 'Plugins.Enable',
    target: 'demo',
    outcome: 'Succeeded',
    statusCode: 200,
    requestId: '0HN-DEMO-1'
  },
  {
    timestampUtc: '2026-01-02T03:00:00Z',
    operator: 'unknown',
    action: 'Settings.Write',
    target: null,
    outcome: 'Faulted',
    statusCode: 500,
    requestId: null
  }
];

const originalMatchMedia = window.matchMedia;

/** 固定窄屏：表格降级为列表。 */
function stubNarrow(): void {
  window.matchMedia = ((query: string) => ({
    matches: false,
    media: query,
    onchange: null,
    addEventListener: () => {},
    removeEventListener: () => {},
    addListener: () => {},
    removeListener: () => {},
    dispatchEvent: () => false
  })) as typeof window.matchMedia;
}

describe('插件审计视图', () => {
  beforeEach(() => {
    applyTestTokens();
    queryState.params = new URLSearchParams();
    signIn();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    window.matchMedia = originalMatchMedia;
  });

  it('默认读取 100 条，本地化结果并说明状态码口径', async () => {
    const requested = stubApi([{ path: '/plugins/audits', body: AUDITS }]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText('Plugins.Enable')).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.audits.outcomeSucceeded)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.audits.outcomeFaulted)).toBeInTheDocument();
    expect(screen.getByText('500')).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.audits.statusNote)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.audits.retentionNote)).toBeInTheDocument();
    expect(requested.some((url) => url.includes('/plugins/audits') && url.includes('limit=100'))).toBe(true);
    // 请求标识可复制。
    expect(screen.getByRole('button', { name: zhCN.plugins.audits.copyRequestId })).toBeInTheDocument();
  });

  it('地址里的读取条数生效', async () => {
    queryState.params = new URLSearchParams('limit=500');
    const requested = stubApi([{ path: '/plugins/audits', body: [] }]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    await waitFor(() => expect(requested.some((url) => url.includes('limit=500'))).toBe(true));
  });

  it('非法读取条数回到默认 100', async () => {
    queryState.params = new URLSearchParams('limit=7');
    const requested = stubApi([{ path: '/plugins/audits', body: [] }]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    await waitFor(() => expect(requested.some((url) => url.includes('limit=100'))).toBe(true));
  });

  it('空审计说明只保留最近一段', async () => {
    stubApi([{ path: '/plugins/audits', body: [] }]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.plugins.audits.emptyTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.audits.emptyDescription)).toBeInTheDocument();
  });

  it('读取失败显示可重试错误态', async () => {
    stubApi([{ path: '/plugins/audits', body: { code: 'test.failure', detail: 'boom' }, status: 500 }]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.errors.server.message)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.retry })).toBeInTheDocument();
  });

  it('审计存储不可用显示专用错误态并可重试', async () => {
    let calls = 0;
    vi.stubGlobal('fetch', vi.fn(async () => {
      calls += 1;
      return new Response(null, { status: 503 });
    }));
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.plugins.audits.storageUnavailableTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.audits.storageUnavailableDescription)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.plugins.audits.emptyTitle)).toBeNull();

    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.audits.storageUnavailableRetry }));
    await waitFor(() => expect(calls).toBeGreaterThanOrEqual(2));
  });

  it('首屏加载显示骨架', async () => {
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => {})));
    renderWithIntl(<AuditsView locale="zh-CN" />);

    await waitFor(() => expect(screen.getAllByRole('status').length).toBeGreaterThan(0));
    expect(document.body.textContent).toContain(zhCN.common.loading);
  });

  it('未知审计结果按未识别呈现，不丢失其余记录', async () => {
    stubApi([{
      path: '/plugins/audits',
      body: [
        { ...AUDITS[0], outcome: 'Archived' },
        AUDITS[1]
      ]
    }]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.plugins.audits.outcomeUnknown)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.audits.outcomeFaulted)).toBeInTheDocument();
  });

  it('202 审计结果显示为已受理', async () => {
    stubApi([{
      path: '/plugins/audits',
      body: [{ ...AUDITS[0], action: 'Host.Restart', statusCode: 202 }]
    }]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.plugins.audits.outcomeAccepted)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.plugins.audits.outcomeSucceeded)).toBeNull();
  });

  it('窄屏降级为列表，结果与复制入口仍可用', async () => {
    stubNarrow();
    stubApi([{ path: '/plugins/audits', body: AUDITS }]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText(/Plugins\.Enable/)).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('table')).toBeNull());
    expect(screen.getByText(zhCN.plugins.audits.outcomeSucceeded)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.audits.copyRequestId })).toBeInTheDocument();
  });

  it('无插件查看权限时不渲染数据也不发请求', async () => {
    signIn({ pluginsView: false });
    const requested = stubApi([{ path: '/plugins/audits', body: AUDITS }]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.forbidden.title)).toBeInTheDocument();
    expect(requested).toHaveLength(0);
  });

  it('插件工作区 view=audits 渲染审计视图并保留页签顺序', async () => {
    queryState.params = new URLSearchParams('view=audits');
    stubApi([
      { path: '/plugins/audits', body: AUDITS },
      { path: '/plugins', body: { items: [] } }
    ]);
    renderWithIntl(<PluginsView locale="zh-CN" />);

    expect(await screen.findByText('Plugins.Enable')).toBeInTheDocument();
    // 审计由页签标识，内容区不重复渲染同名区块标题。
    expect(screen.getAllByText(zhCN.plugins.audits.title)).toHaveLength(1);
    expect(screen.getByText(zhCN.plugins.views.list)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.trustedAuthors)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.title)).toBeInTheDocument();
  });
});
