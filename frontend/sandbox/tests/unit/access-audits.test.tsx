import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { AccessView } from '@/components/access/AccessView';
import { AuditsView } from '@/components/access/AuditsView';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});

const AUDITS = [
  {
    timestampUtc: '2026-01-02T03:04:05Z',
    operator: 'furion',
    action: 'Plugins.Enable',
    target: 'demo',
    outcome: 'Succeeded',
    statusCode: 200,
    requestId: '0HN-DEMO-1',
  },
  {
    timestampUtc: '2026-01-02T03:00:00Z',
    operator: 'unknown',
    action: 'Settings.Write',
    target: null,
    outcome: 'Faulted',
    statusCode: 500,
    requestId: null,
  },
];

const originalMatchMedia = window.matchMedia;

function stubNarrow(): void {
  window.matchMedia = ((query: string) => ({
    matches: false,
    media: query,
    onchange: null,
    addEventListener: () => {},
    removeEventListener: () => {},
    addListener: () => {},
    removeListener: () => {},
    dispatchEvent: () => false,
  })) as typeof window.matchMedia;
}

describe('管理审计视图', () => {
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

  it('默认读取 20 条，本地化结果并说明状态码口径', async () => {
    const requested = stubApi([{ path: '/plugins/audits', body: AUDITS }]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText('Plugins.Enable')).toBeInTheDocument();
    expect(screen.getByText(zhCN.access.audits.outcomeSucceeded)).toBeInTheDocument();
    expect(screen.getByText(zhCN.access.audits.outcomeFaulted)).toBeInTheDocument();
    expect(screen.getByText('500')).toBeInTheDocument();
    expect(screen.getByText(zhCN.common.hostScope)).toBeInTheDocument();
    expect(screen.getByText(zhCN.access.audits.statusNote)).toBeInTheDocument();
    expect(screen.getByText(zhCN.access.audits.retentionNote)).toBeInTheDocument();
    expect(requested.some((url) => url.includes('/plugins/audits') && url.includes('limit=20'))).toBe(true);
    expect(screen.getByRole('button', { name: zhCN.access.audits.copyRequestId })).toBeInTheDocument();
  });

  it('地址里的读取条数生效', async () => {
    queryState.params = new URLSearchParams('limit=500');
    const requested = stubApi([{ path: '/plugins/audits', body: [] }]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    await waitFor(() => expect(requested.some((url) => url.includes('limit=500'))).toBe(true));
  });

  it('非法读取条数回到默认 20', async () => {
    queryState.params = new URLSearchParams('limit=7');
    const requested = stubApi([{ path: '/plugins/audits', body: [] }]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    await waitFor(() => expect(requested.some((url) => url.includes('limit=20'))).toBe(true));
  });

  it('空审计说明只保留最近一段', async () => {
    stubApi([{ path: '/plugins/audits', body: [] }]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.access.audits.emptyTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.access.audits.emptyDescription)).toBeInTheDocument();
  });

  it('读取失败显示可重试错误态', async () => {
    stubApi([{ path: '/plugins/audits', body: { code: 'test.failure', detail: 'boom' }, status: 500 }]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.errors.server.message)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.retry })).toBeInTheDocument();
  });

  it('审计存储不可用显示专用错误态并可重试', async () => {
    let calls = 0;
    vi.stubGlobal(
      'fetch',
      vi.fn(async () => {
        calls += 1;
        return new Response(null, { status: 503 });
      }),
    );
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.access.audits.storageUnavailableTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.access.audits.storageUnavailableDescription)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.access.audits.emptyTitle)).toBeNull();

    await userEvent.click(screen.getByRole('button', { name: zhCN.access.audits.storageUnavailableRetry }));
    await waitFor(() => expect(calls).toBeGreaterThanOrEqual(2));
  });

  it('首屏加载显示骨架', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(() => new Promise<Response>(() => {})),
    );
    renderWithIntl(<AuditsView locale="zh-CN" />);

    await waitFor(() => expect(screen.getAllByRole('status').length).toBeGreaterThan(0));
    expect(document.body.textContent).toContain(zhCN.common.loading);
  });

  it('未知审计结果按未识别呈现，不丢失其余记录', async () => {
    stubApi([
      {
        path: '/plugins/audits',
        body: [{ ...AUDITS[0], outcome: 'Archived' }, AUDITS[1]],
      },
    ]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.access.audits.outcomeUnknown)).toBeInTheDocument();
    expect(screen.getByText(zhCN.access.audits.outcomeFaulted)).toBeInTheDocument();
  });

  it('202 审计结果优先按 outcome 显示，不把失败标成已受理', async () => {
    stubApi([
      {
        path: '/plugins/audits',
        body: [
          { ...AUDITS[0], action: 'Host.Restart', statusCode: 202 },
          { ...AUDITS[1], statusCode: 202 },
        ],
      },
    ]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.access.audits.outcomeSucceeded)).toBeInTheDocument();
    expect(screen.getByText(zhCN.access.audits.outcomeFaulted)).toBeInTheDocument();
    expect(screen.queryByText('已受理')).toBeNull();
  });

  it('旧宿主的已受理结果按未知结果呈现', async () => {
    stubApi([
      {
        path: '/plugins/audits',
        body: [{ ...AUDITS[0], outcome: 'Accepted', action: 'Host.Restart', statusCode: 202 }],
      },
    ]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.access.audits.outcomeUnknown)).toBeInTheDocument();
  });

  it('Host.Restart 失败按 outcome 显示且单请求单条审计', async () => {
    stubApi([
      {
        path: '/plugins/audits',
        body: [
          {
            timestampUtc: '2026-01-02T03:04:05Z',
            operator: 'furion',
            action: 'Host.Restart',
            target: 'host',
            outcome: 'Faulted',
            statusCode: 202,
            requestId: 'trace-restart-1',
          },
        ],
      },
    ]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText('Host.Restart')).toBeInTheDocument();
    expect(screen.getAllByText('Host.Restart')).toHaveLength(1);
    expect(screen.getByText(zhCN.common.hostScope)).toBeInTheDocument();
    expect(screen.getByText(zhCN.access.audits.outcomeFaulted)).toBeInTheDocument();
    expect(screen.getByText('202')).toBeInTheDocument();
    expect(screen.queryByText('已受理')).toBeNull();
  });

  it('窄屏降级为列表，结果与复制入口仍可用', async () => {
    stubNarrow();
    stubApi([{ path: '/plugins/audits', body: AUDITS }]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText(/Plugins\.Enable/)).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('table')).toBeNull());
    expect(screen.getByText(zhCN.access.audits.outcomeSucceeded)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.access.audits.copyRequestId })).toBeInTheDocument();
  });

  it('无审计查看权限时不渲染数据也不发请求', async () => {
    signIn({ auditsView: false, pluginsView: false });
    const requested = stubApi([{ path: '/plugins/audits', body: AUDITS }]);
    renderWithIntl(<AuditsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.forbidden.title)).toBeInTheDocument();
    expect(requested).toHaveLength(0);
  });

  it('访问工作区 view=audits 渲染审计视图并保留页签顺序', async () => {
    queryState.params = new URLSearchParams('view=audits');
    stubApi([
      { path: '/plugins/audits', body: AUDITS },
      { path: '/access', body: { available: true, providerPluginId: 'furion-identity' } },
    ]);
    renderWithIntl(<AccessView locale="zh-CN" />);

    expect(await screen.findByText('Plugins.Enable')).toBeInTheDocument();
    expect(screen.getAllByText(zhCN.access.audits.title)).toHaveLength(1);
    expect(screen.getByText(zhCN.access.users)).toBeInTheDocument();
    expect(screen.getByText(zhCN.access.roles)).toBeInTheDocument();
  });

  it('访问工作区未知视图回退用户页并提示', async () => {
    queryState.params = new URLSearchParams('view=bogus');
    stubApi([
      { path: '/access', body: { available: true, providerPluginId: 'furion-identity' } },
      { path: '/access/users', body: [] },
      { path: '/access/roles', body: [] },
    ]);
    renderWithIntl(<AccessView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.common.noticeUnknownView)).toBeInTheDocument();
  });

  it('访问工作区无权查看审计时回退用户页并提示', async () => {
    signIn({ auditsView: false });
    queryState.params = new URLSearchParams('view=audits');
    stubApi([
      { path: '/access', body: { available: true, providerPluginId: 'furion-identity' } },
      { path: '/access/users', body: [] },
      { path: '/access/roles', body: [] },
    ]);
    renderWithIntl(<AccessView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.access.noticeAuditsForbidden)).toBeInTheDocument();
  });

  it('仅有 audits.view 时直接渲染审计视图且不请求访问管理面', async () => {
    signIn({ accessView: false, auditsView: true });
    queryState.params = new URLSearchParams('view=audits');
    const requested = stubApi([{ path: '/plugins/audits', body: AUDITS }]);
    renderWithIntl(<AccessView locale="zh-CN" />);

    expect(await screen.findByText('Plugins.Enable')).toBeInTheDocument();
    expect(requested.some((url) => url.includes('/access'))).toBe(false);
    expect(screen.queryByText(zhCN.access.noticeAuditsForbidden)).toBeNull();
    expect(screen.queryByText(zhCN.access.users)).toBeNull();
    expect(screen.queryByText(zhCN.access.roles)).toBeNull();
  });

  it('仅有 audits.view 且未指定视图时默认显示审计', async () => {
    signIn({ accessView: false, auditsView: true });
    const requested = stubApi([{ path: '/plugins/audits', body: AUDITS }]);
    renderWithIntl(<AccessView locale="zh-CN" />);

    expect(await screen.findByText('Plugins.Enable')).toBeInTheDocument();
    expect(requested.some((url) => url.includes('/access'))).toBe(false);
  });

  it('仅有 audits.view 访问用户视图时回退审计并提示缺少访问权限', async () => {
    signIn({ accessView: false, auditsView: true });
    queryState.params = new URLSearchParams('view=users');
    const requested = stubApi([{ path: '/plugins/audits', body: AUDITS }]);
    renderWithIntl(<AccessView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.access.noticeAccessForbidden)).toBeInTheDocument();
    expect(await screen.findByText('Plugins.Enable')).toBeInTheDocument();
    expect(requested.some((url) => url.includes('/access'))).toBe(false);
  });
});
