import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { PluginDetail } from '@/components/plugins/PluginDetail';
import { useTasks } from '@/stores/tasks';
import { applyTestTokens, NOW_UTC, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import type { ApiRoute } from '../support/api';
import { stubApi } from '../support/api';

// 图标底板使用 StyleX 源码，vitest 不编译 .stylex.ts；这里只替换样式对象。
vi.mock('@/components/plugins/plugin-icon.stylex', () => ({ pluginIconTile: {} }));

/** 构造插件详情模拟载荷。 */
function pluginDetail(options: { source?: 'installed' | 'developer'; system?: boolean; state?: string; failure?: string | null } = {}) {
  return {
    identity: {
      pluginId: 'demo',
      name: 'Demo',
      version: '1.0.0',
      state: options.state ?? 'enabled',
      source: options.source ?? 'installed',
      failure: options.failure ?? null
    },
    about: {
      description: '示例插件',
      author: 'Furion',
      company: null,
      contactEmail: null,
      contactUrl: null,
      license: 'MIT',
      repository: null,
      targetFurionVersion: '6.0',
      iconUrl: null,
      homepage: null
    },
    deployment: {
      shape: 'inProcess',
      slot: 'plugin',
      entry: 'Demo.dll',
      system: options.system ?? false,
      hasFrontend: false,
      hasProcess: false,
      targetFrameworks: ['net11.0'],
      sharedContracts: []
    },
    dependencies: [],
    nugetPackages: {},
    endpoints: [{ method: 'GET', path: '/hello', permission: null, anonymous: false }],
    signature: { signed: false, signer: null, fingerprint: null, signedAt: null },
    licensing: { required: true },
    documents: null
  };
}

/** 插件健康模拟载荷。 */
const HEALTH = {
  pluginId: 'demo',
  status: 'healthy',
  checkedAtUtc: NOW_UTC,
  checks: [{ name: 'database', status: 'healthy', description: 'ok', durationMs: 1, kernel: false }]
};

/** 空台账：没有待重启、待清理与残留报告。 */
const EMPTY_LEDGERS: ApiRoute[] = [
  { path: '/plugins/pending-restarts', body: [] },
  { path: '/plugins/pending-cleanup', body: [] },
  { path: '/plugins/cleanup-dead-letters', body: [] },
  { path: '/plugins/residue', body: [] }
];

/** 详情、列表、健康与台账的路由表；具体路径排在宽泛路径之前。 */
function routes(body: ReturnType<typeof pluginDetail>, ledgers: ApiRoute[] = EMPTY_LEDGERS) {
  return [
    { path: '/plugins/demo/health', body: HEALTH },
    { path: '/plugins/demo', body },
    ...ledgers,
    {
      path: '/plugins',
      body: {
        items: [{
          pluginId: 'demo',
          name: 'Demo',
          version: '1.0.0',
          state: body.identity.state,
          source: body.identity.source,
          slot: 'plugin',
          system: body.deployment.system,
          iconUrl: null,
          publicPath: '/furion/demo'
        }]
      }
    }
  ];
}

/** 渲染插件详情。 */
function renderDetail(options: { action?: string; onActionHandled?: () => void } = {}) {
  const onActionHandled = options.onActionHandled ?? vi.fn();
  renderWithIntl(
    <PluginDetail
      pluginId="demo"
      locale="zh-CN"
      action={options.action ?? null}
      onActionHandled={onActionHandled}
      onBack={vi.fn()}
    />
  );
  return { onActionHandled };
}

/** 打开详情头部的「更多」菜单并返回菜单节点。 */
async function openMoreMenu(): Promise<HTMLElement> {
  await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.actions.more }));
  return screen.findByRole('menu');
}

/**
 * 菜单项的可访问名匹配。
 *
 * 禁用项会把「原因」并入可访问名，因此按前缀匹配动作名称。
 */
function menuItemName(label: string): RegExp {
  return new RegExp('^' + label);
}

describe('插件详情动作显隐', () => {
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

  it('运行中的普通插件主操作是禁用，重载、升级与卸载收进更多菜单', async () => {
    stubApi(routes(pluginDetail()));
    renderDetail();

    expect(await screen.findByRole('heading', { name: 'Demo' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.actions.disable })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.plugins.actions.enable })).not.toBeInTheDocument();

    const menu = await openMoreMenu();
    expect(within(menu).getByRole('menuitem', { name: zhCN.plugins.actions.reload })).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: zhCN.plugins.actions.upgrade })).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: zhCN.plugins.actions.uninstall })).toBeInTheDocument();
  });

  it('已禁用插件的主操作改为启用，禁用不再出现', async () => {
    stubApi(routes(pluginDetail({ state: 'disabled' })));
    renderDetail();

    expect(await screen.findByRole('heading', { name: 'Demo' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.actions.enable })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.plugins.actions.disable })).not.toBeInTheDocument();
  });

  it('开发模式插件不提供启停主操作，菜单项显示为禁用并说明来源限制', async () => {
    stubApi(routes(pluginDetail({ source: 'developer' })));
    renderDetail();

    expect(await screen.findByRole('heading', { name: 'Demo' })).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.developerSourceTitle)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.plugins.actions.enable })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.plugins.actions.disable })).not.toBeInTheDocument();

    const menu = await openMoreMenu();
    const reloadItem = within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.reload) });
    expect(reloadItem).toHaveAttribute('aria-disabled', 'true');
    expect(within(menu).getAllByText(zhCN.plugins.pluginActionReasonDeveloper).length).toBeGreaterThan(0);
  });

  it('系统插件缺少信任权限时保留信任提示，重载、升级与卸载都禁用', async () => {
    signIn({ pluginsTrust: false, pluginsManage: false });
    stubApi(routes(pluginDetail({ system: true })));
    renderDetail();

    expect(await screen.findByRole('heading', { name: 'Demo' })).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.systemTrustRequiredTitle)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.plugins.actions.disable })).not.toBeInTheDocument();

    const menu = await openMoreMenu();
    expect(within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.reload) })).toHaveAttribute('aria-disabled', 'true');
    expect(within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.uninstall) })).toHaveAttribute('aria-disabled', 'true');
    expect(within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.upgrade) })).toHaveAttribute('aria-disabled', 'true');
    expect(within(menu).getAllByText(zhCN.plugins.pluginActionReasonSystemTrust).length).toBeGreaterThan(0);
  });

  it('卸载确认框保留同时删除插件数据的选项', async () => {
    stubApi(routes(pluginDetail()));
    renderDetail();

    await screen.findByRole('heading', { name: 'Demo' });
    const menu = await openMoreMenu();
    await userEvent.click(within(menu).getByRole('menuitem', { name: zhCN.plugins.actions.uninstall }));

    expect(await screen.findByText(zhCN.plugins.confirm.uninstallRemoveDataLabel)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.confirm.uninstallRemoveDataHint)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.confirm.actionUninstall })).toBeInTheDocument();
  });

  it('URL 带动作时在详情就绪后打开确认框并清除动作', async () => {
    stubApi(routes(pluginDetail()));
    const { onActionHandled } = renderDetail({ action: 'disable' });

    expect(await screen.findByText(/禁用 Demo/)).toBeInTheDocument();
    expect(onActionHandled).toHaveBeenCalledTimes(1);
  });

  it('缺少动作权限的菜单项直接隐藏，其余动作仍可用', async () => {
    signIn({ pluginsReload: false, pluginsUninstall: false });
    stubApi(routes(pluginDetail()));
    renderDetail();

    await screen.findByRole('heading', { name: 'Demo' });
    const menu = await openMoreMenu();
    expect(within(menu).queryByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.reload) })).toBeNull();
    expect(within(menu).queryByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.uninstall) })).toBeNull();
    expect(within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.upgrade) })).toBeInTheDocument();
  });

  it('失败态显示后端原文并提供查看事件与重新启用入口', async () => {
    stubApi(routes(pluginDetail({ state: 'failed', failure: 'Activation failed: dependency missing' })));
    renderDetail();

    expect(await screen.findByRole('heading', { name: 'Demo' })).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.failureSummary)).toBeInTheDocument();
    expect(screen.getByText('Activation failed: dependency missing')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.failureViewEvents })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.failureReEnable })).toBeInTheDocument();
    // 失败插件的主操作是重新启用，失败摘要里另给一个同名入口。
    expect(screen.getByRole('button', { name: zhCN.plugins.actions.enable })).toBeInTheDocument();
  });
});

describe('插件详情运行状态条', () => {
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

  it('待重启、待清理与残留报告合成为一条运行状态，并逐项给出下一步', async () => {
    stubApi(routes(pluginDetail(), [
      { path: '/plugins/pending-restarts', body: [{ pluginId: 'demo', version: '1.1.0', reason: 'upgrade' }] },
      { path: '/plugins/pending-cleanup', body: [{ pluginId: 'demo' }] },
      { path: '/plugins/cleanup-dead-letters', body: [] },
      {
        path: '/plugins/residue',
        body: [{ pluginId: 'demo', status: 'clean', staleBackup: false, leaks: [], probes: [], suspectedCauses: [] }]
      }
    ]));
    renderDetail();

    expect(await screen.findByRole('heading', { name: zhCN.plugins.runtimeTitle })).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.reasonUpgrade)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.runtimeNextRestart)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.runtimeNextCleanup)).toBeInTheDocument();
    // 残留报告为 clean 时只陈述报告范围，不能被说成零残留。
    expect(screen.getByText(zhCN.plugins.runtimeNextResidueClean)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.runtime.restart })).toBeInTheDocument();
  });

  it('没有待重启、待清理与异常残留时不渲染运行状态条', async () => {
    stubApi(routes(pluginDetail()));
    renderDetail();

    await screen.findByRole('heading', { name: 'Demo' });
    await waitFor(() => expect(screen.queryByRole('heading', { name: zhCN.plugins.runtimeTitle })).not.toBeInTheDocument());
  });
});
