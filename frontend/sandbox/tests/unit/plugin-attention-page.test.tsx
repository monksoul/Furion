import { screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { PluginsAttentionView } from '@/components/plugins/PluginsAttentionView';
import { buildAttentionItems, summarizeAttention } from '@/lib/attention-summary';
import { useTasks } from '@/stores/tasks';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

const LEDGER_PATHS = [
  '/plugins/pending-restarts',
  '/plugins/pending-cleanup',
  '/plugins/cleanup-dead-letters',
  '/plugins/residue',
];

const EMPTY_LEDGERS = LEDGER_PATHS.map((path) => ({ path, body: [] }));
const EMPTY_HEALTH = { path: '/health/plugins', body: { items: [] } };

const PAGE_FIXTURE = {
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

const PAGE_TOTAL = summarizeAttention(
  buildAttentionItems({
    restarts: PAGE_FIXTURE.restarts,
    cleanup: PAGE_FIXTURE.cleanup,
    deadLetters: PAGE_FIXTURE.deadLetters,
    residue: PAGE_FIXTURE.residue,
  }),
).total;

function fixtureRoutes(): { path: string; body: unknown }[] {
  return [
    { path: '/plugins/pending-restarts', body: PAGE_FIXTURE.restarts },
    { path: '/plugins/pending-cleanup', body: PAGE_FIXTURE.cleanup },
    { path: '/plugins/cleanup-dead-letters', body: PAGE_FIXTURE.deadLetters },
    { path: '/plugins/residue', body: PAGE_FIXTURE.residue },
    EMPTY_HEALTH,
  ];
}

describe('插件待处理页', () => {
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

  it('加载中显示骨架，四个区块标题始终可见', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(() => new Promise<Response>(() => undefined)),
    );
    renderWithIntl(<PluginsAttentionView locale="zh-CN" />);

    expect(screen.getByRole('heading', { name: zhCN.plugins.attention.pendingRestarts })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.plugins.attention.pendingCleanup })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.plugins.attention.deadLetters })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.plugins.attention.residue })).toBeInTheDocument();
    expect(screen.getAllByRole('status').length).toBeGreaterThan(0);
    expect(screen.queryByText(zhCN.plugins.attention.cleanTitle)).not.toBeInTheDocument();
  });

  it('单块失败显示该块错误，其他没有条目的区块不渲染', async () => {
    stubApi([
      { path: '/plugins/pending-restarts', body: { code: 'server_error' }, status: 500 },
      { path: '/plugins/pending-cleanup', body: [] },
      { path: '/plugins/cleanup-dead-letters', body: [] },
      { path: '/plugins/residue', body: [] },
      EMPTY_HEALTH,
    ]);
    renderWithIntl(<PluginsAttentionView locale="zh-CN" />);

    expect(await screen.findByText('宿主处理请求时出错。')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.retry })).toBeInTheDocument();
    expect(screen.queryByText(zhCN.plugins.attention.noPendingCleanup)).toBeNull();
    expect(screen.queryByText(zhCN.plugins.attention.noDeadLetters)).toBeNull();
    expect(screen.queryByText(zhCN.plugins.attention.noResidue)).toBeNull();
  });

  it('四个台账都为空时只显示一个空的待处理状态', async () => {
    stubApi([...EMPTY_LEDGERS, EMPTY_HEALTH]);
    renderWithIntl(<PluginsAttentionView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.plugins.attention.cleanTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.cleanDescription)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.cleanReportScope)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.plugins.attention.noPendingRestarts)).toBeNull();
    expect(screen.queryByText(zhCN.plugins.attention.noPendingCleanup)).toBeNull();
    expect(screen.queryByText(zhCN.plugins.attention.noDeadLetters)).toBeNull();
    expect(screen.queryByText(zhCN.plugins.attention.noResidue)).toBeNull();
    expect(screen.queryByText('宿主处理请求时出错。')).toBeNull();
  });

  it('有数据时区块头显示数量、残留按四种状态解释，计数与共用函数一致', async () => {
    stubApi(fixtureRoutes());
    renderWithIntl(<PluginsAttentionView locale="zh-CN" />);

    expect(await screen.findByText('restart-a')).toBeInTheDocument();
    expect(screen.getByTitle('1')).toBeInTheDocument();
    expect(screen.getByTitle('2')).toBeInTheDocument();
    expect(screen.getAllByTitle('3')).toHaveLength(2);
    expect(screen.queryByTitle('5')).toBeNull();
    expect(PAGE_TOTAL).toBe(9);
    expect(screen.getByTitle(String(PAGE_TOTAL))).toBeInTheDocument();

    expect(screen.getByText('2.0.0')).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.reasonUpgrade)).toBeInTheDocument();
    expect(screen.getByText(zhCN.attention.nextRestartUpgrade)).toBeInTheDocument();
    expect(screen.getAllByRole('button', { name: zhCN.plugins.attention.restartNow })).toHaveLength(1);

    expect(screen.getByText(zhCN.plugins.attention.pendingCleanupHint)).toBeInTheDocument();
    expect(screen.getAllByText(zhCN.plugins.attention.pendingCleanupItemHint).length).toBe(2);

    expect(screen.getByText('3 次失败')).toBeInTheDocument();
    expect(screen.getAllByText(zhCN.plugins.attention.cleanupBlockedHint).length).toBeGreaterThan(0);
    expect((await screen.findAllByRole('button', { name: zhCN.plugins.attention.deadLetterDiagnostics })).length).toBe(
      3,
    );

    expect(screen.getByText(zhCN.plugins.attention.statusClean)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.residueMeaningClean)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.statusNoLoadContext)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.residueMeaningNoLoadContext)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.statusRestartPending)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.residueMeaningRestartPending)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.statusLeakSuspected)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.residueMeaningLeakSuspected)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.staleBackup)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.staleBackupHint)).toBeInTheDocument();
    expect((await screen.findAllByRole('button', { name: zhCN.plugins.attention.viewResidueDiagnostics })).length).toBe(
      2,
    );
  });

  it('没有 host.restart 权限时不渲染立即重启入口', async () => {
    signIn({ hostRestart: false });
    stubApi(fixtureRoutes());
    renderWithIntl(<PluginsAttentionView locale="zh-CN" />);

    expect(await screen.findByText('restart-a')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.plugins.attention.restartNow })).not.toBeInTheDocument();
  });

  it('只有健康失败时显示健康失败区块而不是空态', async () => {
    stubApi([
      ...EMPTY_LEDGERS,
      {
        path: '/health/plugins',
        body: {
          items: [
            {
              pluginId: 'sick',
              status: 'unhealthy',
              checkedAtUtc: '2026-01-01T00:00:00Z',
              checks: [],
            },
            { pluginId: 'fine', status: 'healthy', checkedAtUtc: '2026-01-01T00:00:00Z', checks: [] },
          ],
        },
      },
    ]);
    renderWithIntl(<PluginsAttentionView locale="zh-CN" />);

    expect(await screen.findByRole('heading', { name: zhCN.plugins.attention.healthFailures })).toBeInTheDocument();
    expect(await screen.findByText('sick')).toBeInTheDocument();
    expect(screen.queryByText('fine')).toBeNull();
    expect(screen.queryByText(zhCN.plugins.attention.cleanTitle)).toBeNull();
    expect(screen.getByRole('button', { name: zhCN.plugins.attention.openHealthDetail })).toBeInTheDocument();
  });

  it('缺少 health.view 时不请求健康列表也不显示健康失败区块', async () => {
    signIn({ healthView: false });
    const requested = stubApi([...EMPTY_LEDGERS, EMPTY_HEALTH]);
    renderWithIntl(<PluginsAttentionView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.plugins.attention.cleanTitle)).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: zhCN.plugins.attention.healthFailures })).toBeNull();
    expect(requested.some((url) => url.includes('/health/plugins'))).toBe(false);
  });
});
