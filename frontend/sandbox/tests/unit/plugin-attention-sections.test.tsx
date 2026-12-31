import { screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { PluginsAttentionView } from '@/components/plugins/PluginsAttentionView';
import { useTasks } from '@/stores/tasks';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

const EMPTY_LEDGERS = [
  { path: '/plugins/pending-restarts', body: [] },
  { path: '/plugins/pending-cleanup', body: [] },
  { path: '/plugins/cleanup-dead-letters', body: [] },
  { path: '/plugins/residue', body: [] },
];

const CLEAN_RESIDUE = {
  pluginId: 'clean-demo',
  status: 'clean',
  staleBackup: false,
  leaks: [],
  probes: [],
  suspectedCauses: [],
};

function renderView(): void {
  renderWithIntl(<PluginsAttentionView locale="zh-CN" />);
}

function stubRoutes(routes: { path: string; body: unknown; status?: number }[]): string[] {
  return stubApi([...routes, { path: '/health/plugins', body: { items: [] } }]);
}

describe('插件待处理页的四个区块', () => {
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

  it('待重启、待清理、死信与残留各显示自己的条目', async () => {
    stubRoutes([
      { path: '/plugins/pending-restarts', body: [{ pluginId: 'restart-demo', version: '2.0.0', reason: 'upgrade' }] },
      { path: '/plugins/pending-cleanup', body: [{ pluginId: 'cleanup-demo' }] },
      { path: '/plugins/cleanup-dead-letters', body: [{ pluginId: 'dead-demo', attempts: 3 }] },
      {
        path: '/plugins/residue',
        body: [
          {
            pluginId: 'leak-demo',
            status: 'leak-suspected',
            staleBackup: false,
            leaks: [],
            probes: [],
            suspectedCauses: [],
          },
        ],
      },
    ]);
    renderView();

    expect(await screen.findByRole('heading', { name: zhCN.plugins.attention.pendingRestarts })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.plugins.attention.pendingCleanup })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.plugins.attention.deadLetters })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.plugins.attention.residue })).toBeInTheDocument();
    expect(await screen.findByText('restart-demo')).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.reasonUpgrade)).toBeInTheDocument();
    expect(screen.getByText('cleanup-demo')).toBeInTheDocument();
    expect(screen.getByText('dead-demo')).toBeInTheDocument();
    expect(screen.getByText('leak-demo')).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.statusLeakSuspected)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.residueMeaningLeakSuspected)).toBeInTheDocument();
  });

  it('残留报告按风险排序，待重启优先于已回收', async () => {
    stubRoutes([
      { path: '/plugins/pending-restarts', body: [] },
      { path: '/plugins/pending-cleanup', body: [] },
      { path: '/plugins/cleanup-dead-letters', body: [] },
      {
        path: '/plugins/residue',
        body: [
          { pluginId: 'clean-demo', status: 'clean', staleBackup: false, leaks: [], probes: [], suspectedCauses: [] },
          {
            pluginId: 'restart-demo',
            status: 'restart-pending',
            staleBackup: false,
            leaks: [],
            probes: [],
            suspectedCauses: [],
          },
          {
            pluginId: 'leak-demo',
            status: 'leak-suspected',
            staleBackup: false,
            leaks: [],
            probes: [],
            suspectedCauses: [],
          },
        ],
      },
    ]);
    renderView();

    await screen.findByText('clean-demo');
    const ids = screen.getAllByText(/^(clean-demo|restart-demo|leak-demo)$/).map((element) => element.textContent);
    expect(ids).toEqual(['leak-demo', 'restart-demo', 'clean-demo']);
  });

  it('只有待重启项时 clean 残留不单独成块', async () => {
    stubRoutes([
      { path: '/plugins/pending-restarts', body: [{ pluginId: 'restart-demo', version: '2.0.0', reason: 'unload' }] },
      { path: '/plugins/pending-cleanup', body: [] },
      { path: '/plugins/cleanup-dead-letters', body: [] },
      { path: '/plugins/residue', body: [CLEAN_RESIDUE] },
    ]);
    renderView();

    expect(await screen.findByText('restart-demo')).toBeInTheDocument();
    expect(screen.queryByText('clean-demo')).toBeNull();
    expect(screen.queryByText(zhCN.plugins.attention.cleanReportScope)).toBeNull();
  });

  it('残留报告为空时只显示一个空的待处理状态', async () => {
    stubRoutes(EMPTY_LEDGERS);
    renderView();

    expect(await screen.findByText(zhCN.plugins.attention.cleanTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.cleanDescription)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.plugins.attention.noResidue)).toBeNull();
  });

  it('四块都没有待处理项且残留报告全部 clean 时显示正向空态', async () => {
    stubRoutes([
      { path: '/plugins/pending-restarts', body: [] },
      { path: '/plugins/pending-cleanup', body: [] },
      { path: '/plugins/cleanup-dead-letters', body: [] },
      { path: '/plugins/residue', body: [CLEAN_RESIDUE] },
    ]);
    renderView();

    expect(await screen.findByText(zhCN.plugins.attention.cleanTitle)).toBeInTheDocument();
  });

  it('待重启且带旧备份的残留仍显示诊断入口', async () => {
    stubRoutes([
      { path: '/plugins/pending-restarts', body: [] },
      { path: '/plugins/pending-cleanup', body: [] },
      { path: '/plugins/cleanup-dead-letters', body: [] },
      {
        path: '/plugins/residue',
        body: [
          {
            pluginId: 'restart-backup',
            status: 'restart-pending',
            staleBackup: true,
            leaks: [],
            probes: [],
            suspectedCauses: [],
          },
        ],
      },
    ]);
    renderView();

    expect(await screen.findByText('restart-backup')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.attention.viewResidueDiagnostics })).toBeInTheDocument();
  });

  it('旧版本备份残留显示待清理提示', async () => {
    stubRoutes([
      { path: '/plugins/pending-restarts', body: [] },
      { path: '/plugins/pending-cleanup', body: [] },
      { path: '/plugins/cleanup-dead-letters', body: [] },
      {
        path: '/plugins/residue',
        body: [
          { pluginId: 'backup-demo', status: 'clean', staleBackup: true, leaks: [], probes: [], suspectedCauses: [] },
        ],
      },
    ]);
    renderView();

    expect(await screen.findByText('backup-demo')).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.staleBackup)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.staleBackupHint)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.plugins.attention.cleanTitle)).not.toBeInTheDocument();
  });
});
