import { screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { OverviewView } from '@/components/overview/OverviewView';
import { buildAttentionItems, summarizeAttention } from '@/lib/attention-summary';
import { useTasks } from '@/stores/tasks';
import { applyTestTokens, NOW_UTC, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

function pluginRow(pluginId: string, state: string) {
  return {
    pluginId,
    name: pluginId,
    version: '1.0.0',
    state,
    source: 'installed',
    slot: 'plugin',
    shape: 'inProcess',
    system: false,
    iconUrl: null,
    publicPath: null,
  };
}

const BOOTSTRAP = { apiPrefix: '/furion', brainVersion: '6.1.0+abc123', plugins: [] };
const PLUGIN_ROWS = {
  items: [pluginRow('p-enabled', 'enabled'), pluginRow('p-disabled', 'disabled'), pluginRow('p-failed', 'failed')],
};
const HOST_HEALTH = {
  status: 'healthy',
  totalDurationMs: 12,
  checks: [{ name: 'database', status: 'healthy', durationMs: 3, description: 'database probe' }],
};
const PLUGIN_HEALTH = {
  items: [
    {
      pluginId: 'p-failed',
      status: 'unhealthy',
      checkedAtUtc: NOW_UTC,
      checks: [{ name: 'probe', status: 'unhealthy', description: 'probe failed', durationMs: 3, kernel: false }],
    },
  ],
};
const EVENTS = {
  items: [
    {
      timestampUtc: NOW_UTC,
      pluginId: 'furion',
      targetPluginId: 'p-enabled',
      eventType: 'plugin.enabled',
      level: 'information',
      message: 'demo plugin enabled',
      data: null,
    },
  ],
  total: 1,
  page: 1,
  pageSize: 20,
  plugins: ['furion'],
  captureEnabled: true,
};

const LEDGERS = {
  restarts: [{ pluginId: 'restart-a', version: '2.0.0', reason: 'upgrade' }],
  cleanup: [{ pluginId: 'cleanup-a' }, { pluginId: 'cleanup-b' }],
  deadLetters: [
    { pluginId: 'dead-a', attempts: 3 },
    { pluginId: 'dead-b', attempts: 1 },
    { pluginId: 'dead-c', attempts: 5 },
  ],
  residue: [
    { pluginId: 'res-clean', status: 'clean', staleBackup: false, leaks: [], probes: [], suspectedCauses: [] },
    {
      pluginId: 'res-noload',
      status: 'no-load-context',
      staleBackup: false,
      leaks: [],
      probes: [],
      suspectedCauses: [],
    },
    {
      pluginId: 'res-restart',
      status: 'restart-pending',
      staleBackup: false,
      leaks: [],
      probes: [],
      suspectedCauses: [],
    },
    { pluginId: 'res-leak', status: 'leak-suspected', staleBackup: false, leaks: [], probes: [], suspectedCauses: [] },
    { pluginId: 'res-stale', status: 'clean', staleBackup: true, leaks: [], probes: [], suspectedCauses: [] },
  ],
};

const LEDGER_TOTAL = summarizeAttention(
  buildAttentionItems({
    restarts: LEDGERS.restarts,
    cleanup: LEDGERS.cleanup,
    deadLetters: LEDGERS.deadLetters,
    residue: LEDGERS.residue,
  }),
).total;

function routes(overrides: { path: string; body: unknown; status?: number }[] = []) {
  return [
    ...overrides,
    { path: '/plugins/pending-restarts', body: LEDGERS.restarts },
    { path: '/plugins/pending-cleanup', body: LEDGERS.cleanup },
    { path: '/plugins/cleanup-dead-letters', body: LEDGERS.deadLetters },
    { path: '/plugins/residue', body: LEDGERS.residue },
    { path: '/health/plugins', body: PLUGIN_HEALTH },
    { path: '/health', body: HOST_HEALTH },
    { path: '/frontend', body: BOOTSTRAP },
    { path: '/observability/events', body: EVENTS },
    { path: '/plugins', body: PLUGIN_ROWS },
  ];
}

const EMPTY_ROUTES = [
  { path: '/plugins/pending-restarts', body: [] },
  { path: '/plugins/pending-cleanup', body: [] },
  { path: '/plugins/cleanup-dead-letters', body: [] },
  { path: '/plugins/residue', body: [] },
  { path: '/health/plugins', body: { items: [] } },
  { path: '/health', body: { status: 'healthy', totalDurationMs: 2, checks: [] } },
  { path: '/frontend', body: BOOTSTRAP },
  {
    path: '/observability/events',
    body: { items: [], total: 0, page: 1, pageSize: 20, plugins: [], captureEnabled: true },
  },
  { path: '/plugins', body: { items: [] } },
];

describe('总览页', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    useTasks.setState({ tasks: [] });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    useTasks.setState({ tasks: [] });
  });

  it('加载中按区块显示骨架，标题与信息顺序保持稳定', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(() => new Promise<Response>(() => undefined)),
    );
    renderWithIntl(<OverviewView locale="zh-CN" />);

    expect(screen.getByRole('heading', { name: zhCN.overview.title })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.plugins.attention.title })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.overview.pulseTitle })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.overview.healthTitle })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.overview.activityTitle })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.overview.quickActionsTitle })).toBeInTheDocument();
    const pulse = screen.getByRole('heading', { name: zhCN.overview.pulseTitle });
    const attention = screen.getByRole('heading', { name: zhCN.plugins.attention.title });
    const health = screen.getByRole('heading', { name: zhCN.overview.healthTitle });
    const quickActions = screen.getByRole('heading', { name: zhCN.overview.quickActionsTitle });
    const activity = screen.getByRole('heading', { name: zhCN.overview.activityTitle });
    expect(pulse.compareDocumentPosition(attention) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(attention.compareDocumentPosition(health) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(health.compareDocumentPosition(quickActions) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(quickActions.compareDocumentPosition(activity) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(screen.getAllByRole('status').length).toBeGreaterThan(0);
  });

  it('全部为空时每个区块显示正向空态，不出现错误样式', async () => {
    stubApi(EMPTY_ROUTES);
    renderWithIntl(<OverviewView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.attention.empty)).toBeInTheDocument();
    expect(screen.getByText(zhCN.overview.attentionEmptyDescription)).toBeInTheDocument();
    expect(screen.getByText(zhCN.overview.attentionEmptyScope)).toBeInTheDocument();
    expect(await screen.findByText(zhCN.overview.noPluginsInstalled)).toBeInTheDocument();
    expect(screen.getByText('6.1.0')).toBeInTheDocument();
    expect(screen.getByText('/furion')).toBeInTheDocument();
    expect(await screen.findByText(zhCN.overview.noChecks)).toBeInTheDocument();
    expect(screen.getByText(zhCN.overview.noFailingPlugins)).toBeInTheDocument();
    expect(screen.getByText(zhCN.overview.noFailingPluginsDescription)).toBeInTheDocument();
    expect(screen.getByText(zhCN.overview.activityEmpty)).toBeInTheDocument();
    expect(screen.getByText(zhCN.overview.activityEmptyDescription)).toBeInTheDocument();
    expect(screen.getByText(zhCN.overview.installPlugin)).toBeInTheDocument();
    expect(screen.getByText(zhCN.common.openPlugins)).toBeInTheDocument();
    expect(screen.getAllByText(zhCN.runtime.restart).length).toBeGreaterThan(0);
    expect(screen.queryByText(zhCN.plugins.workspace.openObserve)).not.toBeInTheDocument();
    expect(screen.queryByText('宿主处理请求时出错。')).not.toBeInTheDocument();
  });

  it('单块失败不拖垮其它块：待处理报错，其余区块仍有数据', async () => {
    stubApi(routes([{ path: '/plugins/pending-restarts', body: { code: 'server_error' }, status: 500 }]));
    renderWithIntl(<OverviewView locale="zh-CN" />);

    expect(await screen.findByText('宿主处理请求时出错。')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.retry })).toBeInTheDocument();
    expect(screen.getByText('6.1.0')).toBeInTheDocument();
    expect(screen.getByText('database')).toBeInTheDocument();
    expect(screen.getByText('demo plugin enabled')).toBeInTheDocument();
    expect(screen.queryByText(zhCN.attention.empty)).not.toBeInTheDocument();
  });

  it('按严重度排序、给出下一步与直达动作，计数与插件待处理页共用函数', async () => {
    signIn({ healthView: false });
    stubApi(routes());
    renderWithIntl(<OverviewView locale="zh-CN" />);

    expect(await screen.findByTitle(String(LEDGER_TOTAL))).toBeInTheDocument();
    expect(LEDGER_TOTAL).toBe(9);
    expect(await screen.findByText(zhCN.plugins.attention.pendingRestarts)).toBeInTheDocument();
    expect(screen.getAllByTitle('2')).toHaveLength(1);
    expect(screen.getAllByTitle('3')).toHaveLength(2);
    expect(screen.queryByText(/健康失败/)).not.toBeInTheDocument();

    const rows = screen
      .getAllByRole('listitem')
      .slice(0, 6)
      .map((row) => row.textContent ?? '');
    ['dead-a', 'dead-b', 'dead-c', 'res-leak', 'restart-a', 'cleanup-a'].forEach((pluginId, index) => {
      expect(rows[index]).toContain(pluginId);
    });
    expect(screen.getAllByText(zhCN.attention.nextCleanupBlocked).length).toBe(3);
    expect(screen.getByText(zhCN.attention.nextResidueLeak)).toBeInTheDocument();
    expect(screen.getByText(zhCN.attention.nextRestartUpgrade)).toBeInTheDocument();
    expect(screen.getByText(zhCN.attention.nextCleanup)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.runtime.restart })).toBeInTheDocument();
    expect(screen.getAllByRole('button', { name: zhCN.plugins.attention.viewPending }).length).toBeGreaterThan(0);

    expect(screen.getByText(zhCN.overview.pluginTotalHint)).toBeInTheDocument();
    expect(screen.getByText(zhCN.overview.healthPermissionMissing)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.overview.healthTitle)).not.toBeInTheDocument();
  });

  it('五类事项同时存在时健康失败排在最后', async () => {
    stubApi(
      routes([
        { path: '/plugins/pending-restarts', body: [{ pluginId: 'r', version: '1.0.0', reason: 'unload' }] },
        { path: '/plugins/pending-cleanup', body: [{ pluginId: 'c' }] },
        { path: '/plugins/cleanup-dead-letters', body: [{ pluginId: 'd', attempts: 2 }] },
        {
          path: '/plugins/residue',
          body: [
            { pluginId: 'l', status: 'leak-suspected', staleBackup: false, leaks: [], probes: [], suspectedCauses: [] },
          ],
        },
        {
          path: '/health/plugins',
          body: { items: [{ pluginId: 'h', status: 'unhealthy', checkedAtUtc: NOW_UTC, checks: [] }] },
        },
      ]),
    );
    renderWithIntl(<OverviewView locale="zh-CN" />);

    expect(await screen.findByTitle('5')).toBeInTheDocument();
    expect(screen.getByText(zhCN.attention.healthFailure)).toBeInTheDocument();
    const rows = screen
      .getAllByRole('listitem')
      .slice(0, 5)
      .map((row) => row.textContent ?? '');
    ['d', 'l', 'r', 'c', 'h'].forEach((pluginId, index) => {
      expect(rows[index]).toContain(pluginId);
    });
    expect(screen.getByText(zhCN.attention.nextHealth)).toBeInTheDocument();
  });

  it('系统状态卡片可跳转到对应状态的插件列表', async () => {
    stubApi(routes());
    renderWithIntl(<OverviewView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.overview.pluginTotal)).toBeInTheDocument();
    const hrefs = screen.getAllByRole('link').map((card) => card.getAttribute('href') ?? '');
    expect(hrefs.some((href) => href.endsWith('/zh-CN/plugins/'))).toBe(true);
    expect(hrefs.some((href) => href.endsWith('/zh-CN/plugins/?state=enabled'))).toBe(true);
    expect(hrefs.some((href) => href.endsWith('/zh-CN/plugins/?state=disabled'))).toBe(true);
    expect(hrefs.some((href) => href.endsWith('/zh-CN/plugins/?state=failed'))).toBe(true);
  });

  it('快捷操作提供系统资源入口', async () => {
    stubApi(routes());
    renderWithIntl(<OverviewView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.overview.systemResources)).toBeInTheDocument();
    expect(screen.getByText(zhCN.overview.systemResourcesDescription)).toBeInTheDocument();
  });

  it('快捷操作按权限隐藏，缺少观测权限时不渲染最近活动', async () => {
    signIn({ pluginsInstall: false, hostRestart: false, observabilityView: false });
    stubApi(routes());
    renderWithIntl(<OverviewView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.common.openPlugins)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.overview.installPlugin)).not.toBeInTheDocument();
    expect(screen.queryByText(zhCN.runtime.restart)).not.toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: zhCN.overview.activityTitle })).not.toBeInTheDocument();
  });

  it('缺少插件查看权限时只呈现健康项与健康区块', async () => {
    signIn({ pluginsView: false });
    const requested = stubApi(routes());
    renderWithIntl(<OverviewView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.attention.nextHealth)).toBeInTheDocument();
    expect(await screen.findAllByRole('button', { name: zhCN.plugins.attention.openHealthDetail })).not.toHaveLength(0);
    expect(screen.queryByRole('heading', { name: zhCN.overview.pulseTitle })).not.toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.overview.healthTitle })).toBeInTheDocument();
    const pluginRequests = requested.filter((url) => !url.includes('/health'));
    expect(pluginRequests.every((url) => !url.includes('/plugins'))).toBe(true);
    expect(requested.some((url) => url.includes('/health'))).toBe(true);
  });
});
