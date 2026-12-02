import { screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { PluginsAttentionView } from '@/components/plugins/PluginsAttentionView';
import { buildAttentionItems, summarizeAttention } from '@/lib/attention-summary';
import { useTasks } from '@/stores/tasks';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

/** 四个台账接口的路径。 */
const LEDGER_PATHS = ['/plugins/pending-restarts', '/plugins/pending-cleanup', '/plugins/cleanup-dead-letters', '/plugins/residue'];

/** 四个台账都为空。 */
const EMPTY_LEDGERS = LEDGER_PATHS.map((path) => ({ path, body: [] }));

/** 页面级数据夹具：待重启 1、待清理 2、死信 3、残留 5 行（覆盖四种状态与旧副本）。 */
const PAGE_FIXTURE = {
  restarts: [{ pluginId: 'restart-a', version: '2.0.0', reason: 'upgrade' }],
  cleanup: [{ pluginId: 'cleanup-a' }, { pluginId: 'cleanup-b' }],
  deadLetters: [
    { pluginId: 'dead-a', attempts: 3 },
    { pluginId: 'dead-b', attempts: 1 },
    { pluginId: 'dead-c', attempts: 5 }
  ],
  residue: [
    { pluginId: 'res-clean', status: 'clean', staleBackup: false, leaks: [], probes: [], suspectedCauses: [] },
    { pluginId: 'res-noload', status: 'no-load-context', staleBackup: false, leaks: [], probes: [], suspectedCauses: [] },
    { pluginId: 'res-restart', status: 'restart-pending', staleBackup: false, leaks: [], probes: [], suspectedCauses: [] },
    { pluginId: 'res-leak', status: 'leak-suspected', staleBackup: false, leaks: [], probes: [], suspectedCauses: [] },
    { pluginId: 'res-stale', status: 'clean', staleBackup: true, leaks: [], probes: [], suspectedCauses: [] }
  ]
};

/** 数据夹具对应的待处理总数；干净与不适用回收判定的残留不计入。 */
const PAGE_TOTAL = summarizeAttention(buildAttentionItems({
  restarts: PAGE_FIXTURE.restarts,
  cleanup: PAGE_FIXTURE.cleanup,
  deadLetters: PAGE_FIXTURE.deadLetters,
  residue: PAGE_FIXTURE.residue
})).total;

function fixtureRoutes(): { path: string; body: unknown }[] {
  return [
    { path: '/plugins/pending-restarts', body: PAGE_FIXTURE.restarts },
    { path: '/plugins/pending-cleanup', body: PAGE_FIXTURE.cleanup },
    { path: '/plugins/cleanup-dead-letters', body: PAGE_FIXTURE.deadLetters },
    { path: '/plugins/residue', body: PAGE_FIXTURE.residue }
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
    vi.stubGlobal('fetch', vi.fn(() => new Promise<Response>(() => undefined)));
    renderWithIntl(<PluginsAttentionView locale="zh-CN" />);

    expect(screen.getByRole('heading', { name: zhCN.plugins.attention.pendingRestarts })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.plugins.attention.pendingCleanup })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.plugins.attention.deadLetters })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: zhCN.plugins.attention.residue })).toBeInTheDocument();
    expect(screen.getAllByRole('status').length).toBeGreaterThan(0);
    expect(screen.queryByText(zhCN.plugins.attention.cleanTitle)).not.toBeInTheDocument();
  });

  it('单块失败只影响该块，其它块照常显示空态；失败块有重试', async () => {
    stubApi([
      { path: '/plugins/pending-restarts', body: { code: 'server_error' }, status: 500 },
      { path: '/plugins/pending-cleanup', body: [] },
      { path: '/plugins/cleanup-dead-letters', body: [] },
      { path: '/plugins/residue', body: [] }
    ]);
    renderWithIntl(<PluginsAttentionView locale="zh-CN" />);

    expect(await screen.findByText('宿主处理请求时出错。')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.retry })).toBeInTheDocument();
    expect(await screen.findByText(zhCN.plugins.attention.noPendingCleanup)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.noDeadLetters)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.noResidue)).toBeInTheDocument();
  });

  it('四个台账都为空时每块显示正向空态，不显示“全部干净”', async () => {
    stubApi(EMPTY_LEDGERS);
    renderWithIntl(<PluginsAttentionView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.plugins.attention.noPendingRestarts)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.noPendingCleanup)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.noDeadLetters)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.noResidue)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.noResidueScopeDescription)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.plugins.attention.cleanTitle)).not.toBeInTheDocument();
    expect(screen.queryByText('宿主处理请求时出错。')).not.toBeInTheDocument();
  });

  it('有数据时区块头显示数量、残留按四种状态解释，计数与共用函数一致', async () => {
    stubApi(fixtureRoutes());
    renderWithIntl(<PluginsAttentionView locale="zh-CN" />);

    expect(await screen.findByText('restart-a')).toBeInTheDocument();
    // 区块头的数量徽标：待重启 1、待清理 2、死信 3、残留异常 3（报告共 5 行）。
    expect(screen.getByTitle('1')).toBeInTheDocument();
    expect(screen.getByTitle('2')).toBeInTheDocument();
    expect(screen.getAllByTitle('3')).toHaveLength(2);
    expect(screen.queryByTitle('5')).toBeNull();
    // 页面总数与总览共用 summarizeAttention：死信 3 + 泄漏 1 + 待重启收尾 1 + 旧副本 1 + 待重启 1 + 待清理 2。
    expect(PAGE_TOTAL).toBe(9);
    expect(screen.getByTitle(String(PAGE_TOTAL))).toBeInTheDocument();

    // 待重启：版本、原因与重启后生效的下一步。
    expect(screen.getByText('2.0.0')).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.reasonUpgrade)).toBeInTheDocument();
    expect(screen.getByText(zhCN.attention.nextRestartUpgrade)).toBeInTheDocument();
    // 重启收尾入口在待处理页顶部统一出现一次。
    expect(screen.getAllByRole('button', { name: zhCN.plugins.attention.restartNow })).toHaveLength(1);

    // 待清理：说明是宿主后台清理队列，不承诺时间。
    expect(screen.getByText(zhCN.plugins.attention.pendingCleanupHint)).toBeInTheDocument();
    expect(screen.getAllByText(zhCN.plugins.attention.pendingCleanupItemHint).length).toBe(2);

    // 清理已放弃：失败次数与人工检查指引。
    expect(screen.getByText('3 次失败')).toBeInTheDocument();
    expect(screen.getAllByText(zhCN.plugins.attention.cleanupBlockedHint).length).toBeGreaterThan(0);
    expect((await screen.findAllByRole('button', { name: zhCN.plugins.attention.deadLetterDiagnostics })).length).toBe(3);

    // 残留四状态：每种状态一句“这意味着什么/不代表什么”。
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
    // 疑似泄漏与待重启收尾提供残留诊断入口。
    expect((await screen.findAllByRole('button', { name: zhCN.plugins.attention.viewResidueDiagnostics })).length).toBe(2);
  });

  it('没有 host.restart 权限时不渲染立即重启入口', async () => {
    signIn({ hostRestart: false });
    stubApi(fixtureRoutes());
    renderWithIntl(<PluginsAttentionView locale="zh-CN" />);

    expect(await screen.findByText('restart-a')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.plugins.attention.restartNow })).not.toBeInTheDocument();
  });
});
