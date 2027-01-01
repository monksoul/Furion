import { cleanup, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { TaskCard, type TaskCardVariant } from '@/components/common/tasks/TaskCard';
import { useTasks, type TaskRecord } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';
import { goToQueryUrl } from '@/lib/query';

vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, goToQueryUrl: vi.fn() };
});

function sampleTask(overrides: Partial<TaskRecord> = {}): TaskRecord {
  return {
    id: 'task-1',
    kind: 'install',
    targetId: 'demo',
    targetLabel: 'Demo',
    status: 'running',
    stage: 'stage.uploading',
    startedAt: Date.parse('2026-01-02T03:04:05Z'),
    finishedAt: null,
    error: null,
    trust: null,
    identity: null,
    resultPlugins: [],
    resultState: null,
    receipt: null,
    versionBefore: null,
    options: {},
    file: new File(['x'], 'demo.fpkg'),
    canCancel: false,
    ...overrides,
  };
}

const FAILURE = {
  status: 400,
  code: 'plugin.activation_quarantined',
  traceId: 'trace-1',
  message: 'quarantined',
  messageKey: 'errors.activationQuarantined.message',
  nextStepKey: 'errors.activationQuarantined.next',
};

function renderCard(task: TaskRecord, variant: TaskCardVariant) {
  return renderWithIntl(<TaskCard task={task} locale="zh-CN" variant={variant} />);
}

describe('任务卡片', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    useTasks.setState({ tasks: [] });
    useUi.setState({ taskTrayOpen: false });
  });

  it('重启任务展示前后实例标识、切换结论与启动时间', () => {
    renderCard(
      sampleTask({
        kind: 'restart',
        targetId: null,
        targetLabel: 'host',
        status: 'success',
        stage: 'stage.restarted',
        finishedAt: Date.parse('2026-01-02T03:06:05Z'),
        file: null,
        instanceIdBefore: 'instance-old',
        instanceIdAfter: 'instance-new',
        hostStartedAtUtc: '2026-01-02T03:05:00Z',
      }),
      'tray',
    );

    expect(screen.getByText('instance-old')).toBeInTheDocument();
    expect(screen.getByText('instance-new')).toBeInTheDocument();
    expect(screen.getByText(zhCN.task.restartInstanceChanged)).toBeInTheDocument();
    expect(screen.getByText(new RegExp(zhCN.task.restartInstanceStartedAt))).toBeInTheDocument();
  });

  it('重启前后实例相同时提示无法确认切换', () => {
    renderCard(
      sampleTask({
        kind: 'restart',
        targetId: null,
        targetLabel: 'host',
        status: 'accepted',
        stage: 'stage.accepted',
        finishedAt: Date.parse('2026-01-02T03:06:05Z'),
        file: null,
        instanceIdBefore: 'instance-same',
        instanceIdAfter: 'instance-same',
      }),
      'tray',
    );

    expect(screen.getByText(zhCN.task.restartInstanceUnchanged)).toBeInTheDocument();
  });

  it('托盘变体展示身份、阶段、回执错误、诊断、影响插件与全部动作', () => {
    renderCard(
      sampleTask({
        status: 'error',
        stage: 'stage.installFailed',
        finishedAt: Date.parse('2026-01-02T03:05:05Z'),
        canCancel: true,
        error: FAILURE,
        resultPlugins: ['demo', 'other'],
      }),
      'tray',
    );

    expect(screen.getByText('安装 · Demo')).toBeInTheDocument();
    expect(screen.getByText(new RegExp(zhCN.task.startedAt))).toBeInTheDocument();
    expect(screen.getByText(new RegExp(zhCN.task.finishedAt))).toBeInTheDocument();
    expect(screen.getByText('安装失败')).toBeInTheDocument();
    expect(screen.getByText(zhCN.task.status.error)).toBeInTheDocument();
    expect(screen.getByText(zhCN.errors.activationQuarantined.message)).toBeInTheDocument();
    expect(screen.getByText(/下一步/)).toBeInTheDocument();
    expect(screen.getByText(/plugin\.activation_quarantined/)).toBeInTheDocument();
    expect(screen.getByText(/trace-1/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.copyDiagnostics })).toBeInTheDocument();
    expect(screen.getByText(/影响插件/)).toBeInTheDocument();
    expect(screen.getByText(/demo, other/)).toBeInTheDocument();

    expect(screen.getByRole('button', { name: zhCN.task.cancel })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.retry })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.task.restartHostNow })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.task.openTarget })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.remove })).toBeInTheDocument();
  });

  it('任务中的重启宿主在当前页确认执行并打开任务托盘', async () => {
    stubApi([
      { path: '/health', body: { status: 'healthy', totalDurationMs: 1, checks: [] } },
      { path: '/host/restart', body: { restarted: true, failureReason: null } },
    ]);
    useUi.setState({ taskTrayOpen: false });
    renderCard(
      sampleTask({
        status: 'error',
        stage: 'stage.installFailed',
        finishedAt: Date.parse('2026-01-02T03:05:05Z'),
        error: FAILURE,
      }),
      'tray',
    );

    await userEvent.click(screen.getByRole('button', { name: zhCN.task.restartHostNow }));
    const dialog = await screen.findByRole('alertdialog');
    expect(within(dialog).getByText(zhCN.runtime.restartTitle)).toBeInTheDocument();
    expect(within(dialog).getByText(zhCN.runtime.restartDescription)).toBeInTheDocument();

    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.runtime.restartConfirm }));
    await waitFor(() => expect(useUi.getState().taskTrayOpen).toBe(true));
    expect(useTasks.getState().tasks.some((entry) => entry.kind === 'restart')).toBe(true);
  });

  it('页内变体保留状态、错误码与动作，收起托盘专属信息', () => {
    renderCard(
      sampleTask({
        status: 'error',
        stage: 'stage.installFailed',
        finishedAt: Date.parse('2026-01-02T03:05:05Z'),
        canCancel: true,
        error: FAILURE,
        resultPlugins: ['demo'],
      }),
      'inline',
    );

    expect(screen.queryByText('安装 · Demo')).not.toBeInTheDocument();
    expect(screen.queryByText(new RegExp(zhCN.task.startedAt))).not.toBeInTheDocument();
    expect(screen.queryByText(new RegExp(zhCN.task.finishedAt))).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.task.openTarget })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.common.remove })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.common.copyDiagnostics })).not.toBeInTheDocument();
    expect(screen.queryByText(/trace-1/)).not.toBeInTheDocument();

    expect(screen.getByText('安装失败')).toBeInTheDocument();
    expect(screen.getByText(zhCN.errors.activationQuarantined.message)).toBeInTheDocument();
    expect(screen.getByText(/plugin\.activation_quarantined/)).toBeInTheDocument();
    expect(screen.getByText(/影响插件/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.task.cancel })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.retry })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.task.restartHostNow })).toBeInTheDocument();
  });

  it('重启任务的托盘标题与打开目标入口沿用宿主文案', () => {
    renderCard(
      sampleTask({
        kind: 'restart',
        targetId: null,
        targetLabel: 'host',
        status: 'success',
        stage: 'stage.restarted',
        finishedAt: Date.parse('2026-01-02T03:05:05Z'),
        error: null,
      }),
      'tray',
    );

    expect(screen.getByText('重启 · 宿主')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.task.openTarget })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.remove })).toBeInTheDocument();
  });

  it('回执结论在托盘与页内都展示下一步与待重启信息', () => {
    const receipt = {
      outcome: 'pending-restart' as const,
      messageKey: 'task.receipt.upgradeStaged',
      caveatKey: null,
      nextStepKey: 'task.receipt.restartHost',
      reason: 'upgrade',
      targetVersion: '2.0.0',
      detail: null,
    };
    const task = sampleTask({
      status: 'success',
      stage: 'stage.pendingRestart',
      finishedAt: Date.parse('2026-01-02T03:05:05Z'),
      receipt,
    });

    renderCard(task, 'tray');
    expect(screen.getByText(zhCN.task.receipt.upgradeStaged)).toBeInTheDocument();
    expect(screen.getByText(new RegExp(zhCN.task.receipt.restartHost))).toBeInTheDocument();
    expect(screen.getByText(/2\.0\.0/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.task.restartHostNow })).toBeInTheDocument();

    cleanup();
    renderCard(task, 'inline');
    expect(screen.getByText(zhCN.task.receipt.upgradeStaged)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.task.openTarget })).not.toBeInTheDocument();
  });

  it('不受信任务给出签字信息与批准并重试', () => {
    renderCard(
      sampleTask({
        status: 'needs-trust',
        stage: 'stage.trustRequired',
        trust: {
          pluginId: 'demo',
          fingerprint: 'ABCDEF0123456789',
          signer: 'Furion Author',
          code: 'plugin.untrusted',
          message: 'untrusted',
        },
      }),
      'tray',
    );

    expect(screen.getByText(zhCN.task.trustTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.task.trustDescription)).toBeInTheDocument();
    expect(screen.getByText('Furion Author')).toBeInTheDocument();
    expect(screen.getByText('ABCDEF0123456789')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.task.approveAndRetry })).toBeInTheDocument();
  });

  it('没有信任权限时只提示所需权限，不给批准按钮', () => {
    signIn({ pluginsTrust: false, pluginsManage: false });
    renderCard(
      sampleTask({
        status: 'needs-trust',
        stage: 'stage.trustRequired',
        trust: {
          pluginId: 'demo',
          fingerprint: 'ABCDEF0123456789',
          signer: 'Furion Author',
          code: 'plugin.untrusted',
          message: 'untrusted',
        },
      }),
      'inline',
    );

    expect(screen.getByText(zhCN.task.trustPermissionRequired)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.task.approveAndRetry })).not.toBeInTheDocument();
  });

  it('身份冲突可覆盖并重试，已覆盖时按钮禁用', () => {
    const identity = {
      pluginId: 'demo',
      reason: 'reserved identity',
      code: 'plugin.identity_reserved',
      message: 'reserved',
    };
    renderCard(sampleTask({ status: 'needs-identity', stage: 'stage.identityRequired', identity }), 'tray');
    expect(screen.getByText(zhCN.task.identityTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.task.identityDescription)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.task.overrideAndRetry })).toBeEnabled();
  });

  it('已覆盖保留身份时覆盖按钮禁用', () => {
    renderCard(
      sampleTask({
        status: 'needs-identity',
        stage: 'stage.identityRequired',
        identity: {
          pluginId: 'demo',
          reason: 'reserved identity',
          code: 'plugin.identity_reserved',
          message: 'reserved',
        },
        options: { overrideReservedIdentity: true },
      }),
      'inline',
    );

    expect(screen.getByRole('button', { name: zhCN.task.overrideAndRetry })).toHaveAttribute('aria-disabled', 'true');
  });

  it('刷新后丢失文件的身份冲突任务可移除，避免长期占用任务托盘', async () => {
    const task = sampleTask({
      status: 'needs-identity',
      stage: 'stage.identityRequired',
      identity: {
        pluginId: 'demo',
        reason: 'reservedPrefix',
        code: 'plugin.id_reserved',
        message: 'reserved',
      },
      file: null,
    });
    useTasks.setState({ tasks: [task] });
    renderCard(task, 'tray');

    expect(screen.getByText(zhCN.task.reselectFile)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.task.overrideAndRetry })).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.remove }));
    expect(useTasks.getState().tasks).toEqual([]);
  });

  it('行内丢失文件的待确认任务可直接移除', async () => {
    const task = sampleTask({
      status: 'needs-trust',
      stage: 'stage.trustRequired',
      trust: {
        pluginId: 'demo',
        fingerprint: 'A'.repeat(64),
        signer: 'Acme',
        code: 'plugin.trust_untrusted',
        message: 'untrusted',
      },
      file: null,
    });
    useTasks.setState({ tasks: [task] });
    renderCard(task, 'inline');

    expect(screen.getByText(zhCN.task.reselectFile)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.remove }));
    expect(useTasks.getState().tasks).toEqual([]);
  });

  it('刷新后丢失文件的失败或中断安装任务提示重新选择并可移除', async () => {
    const task = sampleTask({
      status: 'interrupted',
      stage: 'stage.interrupted',
      finishedAt: Date.parse('2026-01-02T03:05:05Z'),
      file: null,
    });
    useTasks.setState({ tasks: [task] });
    renderCard(task, 'inline');

    expect(screen.getByText(zhCN.task.reselectFile)).toBeInTheDocument();
    expect(screen.getByText(zhCN.task.reselectFileNext)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.task.fileUnavailable)).toBeNull();
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.remove }));
    expect(useTasks.getState().tasks).toEqual([]);
  });

  it('取消重启等待后提示宿主可能仍在重启', () => {
    renderCard(
      sampleTask({
        kind: 'restart',
        targetId: null,
        targetLabel: 'host',
        status: 'canceled',
        stage: 'stage.canceled',
        finishedAt: Date.parse('2026-01-02T03:05:05Z'),
        file: null,
      }),
      'tray',
    );

    expect(screen.getByText(zhCN.task.restartCanceled)).toBeInTheDocument();
  });

  it('点击打开目标会先收起任务托盘', async () => {
    useUi.setState({ taskTrayOpen: true });
    renderCard(sampleTask({ targetId: 'demo', targetLabel: 'Demo' }), 'tray');

    await userEvent.click(screen.getByRole('button', { name: zhCN.task.openTarget }));

    expect(useUi.getState().taskTrayOpen).toBe(false);
    expect(vi.mocked(goToQueryUrl)).toHaveBeenCalledWith(expect.stringContaining('id=demo'));
  });
});
