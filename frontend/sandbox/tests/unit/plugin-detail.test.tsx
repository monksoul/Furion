import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { PluginDetail } from '@/components/plugins/PluginDetail';
import { goToQueryUrl } from '@/lib/query';
import { useAppWindows } from '@/stores/app-windows';
import { usePreferences } from '@/stores/preferences';
import { useTasks } from '@/stores/tasks';
import { applyTestTokens, NOW_UTC, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import type { ApiRoute } from '../support/api';
import { stubApi } from '../support/api';

vi.mock('@/components/plugins/plugin-icon.stylex', () => ({ pluginIconTile: {} }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, goToQueryUrl: vi.fn() };
});

function pluginDetail(
  options: {
    source?: 'installed' | 'developer';
    system?: boolean;
    state?: string;
    failure?: string | null;
    pluginId?: string;
    name?: string;
    dependents?: string[];
    shape?: string;
  } = {},
) {
  return {
    identity: {
      pluginId: options.pluginId ?? 'demo',
      name: options.name ?? 'Demo',
      version: '1.0.0',
      state: options.state ?? 'enabled',
      source: options.source ?? 'installed',
      failure: options.failure ?? null,
      trustStatus: 'trusted',
      installedAtUtc: '2026-11-28T00:00:00+08:00',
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
      homepage: null,
    },
    deployment: {
      shape: options.shape ?? 'inProcess',
      slot: 'plugin',
      entry: 'Demo.dll',
      system: options.system ?? false,
      hasFrontend: false,
      hasProcess: false,
      targetFrameworks: ['net11.0'],
      sharedContracts: [],
      hostAssemblies: [],
      administrationContracts: ['Furion.Sandbox.Contracts.IPluginManagement'],
    },
    dependencies: [],
    dependents: options.dependents ?? [],
    nugetPackages: {},
    endpoints: [
      { method: 'GET', path: '/hello', permission: null, anonymous: false, description: 'Greets the caller.' },
    ],
    signature: { signed: false, signer: null, fingerprint: null, signedAt: null },
    licensing: { required: true },
    documents: null,
  };
}

const HEALTH = {
  pluginId: 'demo',
  status: 'healthy',
  checkedAtUtc: NOW_UTC,
  checks: [{ name: 'database', status: 'healthy', description: 'ok', durationMs: 1, kernel: false }],
};

const EMPTY_LEDGERS: ApiRoute[] = [
  { path: '/plugins/pending-restarts', body: [] },
  { path: '/plugins/pending-cleanup', body: [] },
  { path: '/plugins/cleanup-dead-letters', body: [] },
  { path: '/plugins/residue', body: [] },
];

function routes(body: ReturnType<typeof pluginDetail>, ledgers: ApiRoute[] = EMPTY_LEDGERS) {
  return [
    { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] } },
    { path: `/plugins/${body.identity.pluginId}/health`, body: HEALTH },
    { path: `/plugins/${body.identity.pluginId}`, body },
    ...ledgers,
    {
      path: '/plugins',
      body: {
        items: [
          {
            pluginId: body.identity.pluginId,
            name: body.identity.name,
            version: '1.0.0',
            state: body.identity.state,
            source: body.identity.source,
            slot: 'plugin',
            shape: 'inProcess',
            system: body.deployment.system,
            iconUrl: null,
            publicPath: '/furion/' + body.identity.pluginId,
          },
        ],
      },
    },
  ];
}

function renderDetail(options: { action?: string; onActionHandled?: () => void; pluginId?: string } = {}) {
  const onActionHandled = options.onActionHandled ?? vi.fn();
  renderWithIntl(
    <PluginDetail
      pluginId={options.pluginId ?? 'demo'}
      locale="zh-CN"
      action={options.action ?? null}
      onActionHandled={onActionHandled}
      onBack={vi.fn()}
    />,
  );
  return { onActionHandled };
}

async function openMoreMenu(): Promise<HTMLElement> {
  await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.actions.more }));
  return screen.findByRole('menu');
}

function menuItemName(label: string): RegExp {
  return new RegExp('^' + label);
}

describe('插件详情动作显隐', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    useTasks.setState({ tasks: [] });
    usePreferences.setState({ windowMode: false });
    useAppWindows.getState().closeAll();
    vi.mocked(goToQueryUrl).mockClear();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    useTasks.setState({ tasks: [] });
    usePreferences.setState({ windowMode: false });
    useAppWindows.getState().closeAll();
  });

  it('未知插件形态显示未知形态而不是进程内', async () => {
    stubApi(routes(pluginDetail({ shape: 'unknown' })));
    renderDetail();

    expect(await screen.findByText(zhCN.plugins.shapeUnknown)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.plugins.shapeInProcess)).toBeNull();
  });

  it('运行中的普通插件提供禁用与更多操作，重载、升级与卸载收进更多菜单', async () => {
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

  it('失败态插件的主操作是启用，更多菜单中可禁用', async () => {
    stubApi(routes(pluginDetail({ state: 'failed', failure: 'boom' })));
    renderDetail();

    expect(await screen.findByRole('heading', { name: 'Demo' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.actions.enable })).toBeInTheDocument();
    const menu = await openMoreMenu();
    const disableItem = within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.disable) });
    expect(disableItem).not.toHaveAttribute('aria-disabled', 'true');
  });

  it('等待身份确认的任务不阻塞插件动作', async () => {
    useTasks.setState({
      tasks: [
        {
          id: 'pending-confirm',
          kind: 'upgrade',
          targetId: 'demo',
          targetLabel: 'Demo',
          status: 'needs-identity',
          stage: 'stage.identityRequired',
          startedAt: 0,
          finishedAt: null,
          error: null,
          trust: null,
          identity: {
            pluginId: 'demo',
            reason: 'reservedPrefix',
            code: 'plugin.id_reserved',
            message: 'reserved',
          },
          resultPlugins: [],
          resultState: null,
          receipt: null,
          versionBefore: '1.0.0',
          options: {},
          file: null,
          canCancel: false,
        },
      ],
    });
    stubApi(routes(pluginDetail()));
    renderDetail();

    expect(await screen.findByRole('heading', { name: 'Demo' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.actions.disable })).toBeEnabled();
    const menu = await openMoreMenu();
    expect(within(menu).getByRole('menuitem', { name: zhCN.plugins.actions.reload })).not.toHaveAttribute(
      'aria-disabled',
      'true',
    );
  });

  it('已禁用插件的主操作改为启用，禁用不再出现', async () => {
    stubApi(routes(pluginDetail({ state: 'disabled' })));
    renderDetail();

    expect(await screen.findByRole('heading', { name: 'Demo' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.actions.enable })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.plugins.actions.disable })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.plugins.actions.openInApp })).not.toBeInTheDocument();
  });

  it('已启用且有应用入口的插件可在应用中打开', async () => {
    stubApi(routes(pluginDetail()));
    renderDetail();

    expect(await screen.findByRole('heading', { name: 'Demo' })).toBeInTheDocument();
    await userEvent.click(await screen.findByRole('button', { name: zhCN.plugins.actions.openInApp }));

    expect(vi.mocked(goToQueryUrl)).toHaveBeenCalledWith('/zh-CN/apps/?app=demo');
  });

  it('多窗视图开启时点击在应用中打开直接打开窗口', async () => {
    usePreferences.setState({ windowMode: true });
    stubApi(routes(pluginDetail()));
    renderDetail();

    await userEvent.click(await screen.findByRole('button', { name: zhCN.plugins.actions.openInApp }));

    expect(vi.mocked(goToQueryUrl)).not.toHaveBeenCalled();
    expect(useAppWindows.getState().windows.map((item) => item.pluginId)).toEqual(['demo']);
    expect(useAppWindows.getState().activePluginId).toBe('demo');
  });

  it.each(['furion-sandbox', 'furion-identity'])('系统插件 %s 不提供在应用中打开', async (pluginId) => {
    stubApi(routes(pluginDetail({ pluginId, name: pluginId, system: true })));
    renderDetail({ pluginId });

    expect(await screen.findByRole('heading', { name: pluginId })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.plugins.actions.openInApp })).not.toBeInTheDocument();
  });

  it('根槽系统插件 furion-marketplace 可在应用中打开', async () => {
    const pluginId = 'furion-marketplace';
    const detail = pluginDetail({ pluginId, name: 'Furion Marketplace', system: true });
    stubApi([
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] } },
      { path: `/plugins/${pluginId}/health`, body: { ...HEALTH, pluginId } },
      { path: `/plugins/${pluginId}`, body: detail },
      ...EMPTY_LEDGERS,
      {
        path: '/plugins',
        body: {
          items: [
            {
              pluginId,
              name: 'Furion Marketplace',
              version: '1.0.0',
              state: 'enabled',
              source: 'installed',
              slot: 'root',
              shape: 'inProcess',
              system: true,
              iconUrl: null,
              publicPath: '/',
            },
          ],
        },
      },
    ]);
    renderDetail({ pluginId });

    await userEvent.click(await screen.findByRole('button', { name: zhCN.plugins.actions.openInApp }));
    expect(vi.mocked(goToQueryUrl)).toHaveBeenCalledWith('/zh-CN/apps/?app=furion-marketplace');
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
    expect(within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.reload) })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.uninstall) })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.upgrade) })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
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

  it('URL 带升级动作时跳转升级视图并清除动作', async () => {
    stubApi(routes(pluginDetail()));
    const { onActionHandled } = renderDetail({ action: 'upgrade' });

    await waitFor(() => expect(vi.mocked(goToQueryUrl)).toHaveBeenCalledWith('/zh-CN/plugins/?view=upgrade&id=demo'));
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
    expect(
      within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.upgrade) }),
    ).toBeInTheDocument();
  });

  it('失败态显示后端原文并提供查看事件与重新启用入口', async () => {
    stubApi(routes(pluginDetail({ state: 'failed', failure: 'Activation failed: dependency missing' })));
    renderDetail();

    expect(await screen.findByRole('heading', { name: 'Demo' })).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.failureSummary)).toBeInTheDocument();
    expect(screen.getByText('Activation failed: dependency missing')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.failureViewEvents })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.failureReEnable })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.actions.enable })).toBeInTheDocument();
  });

  it('详情 404 显示不存在提示与返回入口，不复用未选择空态', async () => {
    stubApi([
      { path: '/plugins/demo', body: null, status: 404 },
      { path: '/plugins', body: { items: [] } },
    ]);
    renderDetail();

    expect(await screen.findByText(zhCN.plugins.notFoundTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.notFoundDescription)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.backToList })).toBeInTheDocument();
    expect(screen.queryByText(zhCN.plugins.selectPlugin)).toBeNull();
  });

  it('控制台自身的操作确认框补充重启回收说明', async () => {
    stubApi(routes(pluginDetail({ pluginId: 'furion-sandbox', name: 'Furion Sandbox', system: true })));
    renderDetail({ action: 'uninstall', pluginId: 'furion-sandbox' });

    const dialog = await screen.findByRole('dialog');
    expect(dialog.textContent).toContain(zhCN.plugins.confirm.selfOperationNote);
  });

  it('详情展示 P1 字段：信任状态、安装时间、真实入口、管理面契约、端点说明与依赖者', async () => {
    stubApi(routes(pluginDetail({ dependents: ['consumer'] })));
    renderDetail();

    expect(await screen.findByRole('heading', { name: 'Demo' })).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.trustStatusTrusted)).toBeInTheDocument();
    expect(screen.getByText(new RegExp(zhCN.plugins.installedAt))).toBeInTheDocument();
    expect(screen.getByText('Furion.Sandbox.Contracts.IPluginManagement')).toBeInTheDocument();
    expect(screen.getByText('Greets the caller.')).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.pluginDependents)).toBeInTheDocument();
    expect(screen.getByText('consumer')).toBeInTheDocument();
  });

  it('存在依赖者时重载禁用并给出被依赖原因', async () => {
    stubApi(routes(pluginDetail({ dependents: ['consumer'] })));
    renderDetail();

    await screen.findByRole('heading', { name: 'Demo' });
    const menu = await openMoreMenu();
    expect(within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.reload) })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(within(menu).getAllByText(zhCN.plugins.pluginActionReasonDependents).length).toBeGreaterThan(0);
  });

  it('禁用确认框展示依赖清单并可级联', async () => {
    const requested = stubApi([
      { path: '/plugins/demo/disable', body: { plugins: ['demo', 'consumer'], state: 'completed' } },
      ...routes(pluginDetail({ dependents: ['consumer'] })),
    ]);
    renderDetail();

    await screen.findByRole('heading', { name: 'Demo' });
    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.actions.disable }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText(zhCN.plugins.confirm.dependentsTitle)).toBeInTheDocument();
    expect(within(dialog).getByText('consumer')).toBeInTheDocument();
    await userEvent.click(within(dialog).getByLabelText(zhCN.plugins.confirm.cascadeDisableLabel));
    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.plugins.confirm.actionDisable }));

    await waitFor(() =>
      expect(requested.some((url) => url.includes('/plugins/demo/disable') && url.includes('cascade=true'))).toBe(true),
    );
  });

  it('级联包含系统插件且缺少信任权限时禁用级联并说明原因', async () => {
    signIn({ pluginsTrust: false, pluginsManage: false });
    const body = pluginDetail({ dependents: ['sys-consumer'] });
    const baseRoutes = routes(body);
    stubApi([
      ...baseRoutes.slice(0, -1),
      {
        path: '/plugins',
        body: {
          items: [
            {
              pluginId: 'demo',
              name: 'Demo',
              version: '1.0.0',
              state: 'enabled',
              source: 'installed',
              slot: 'plugin',
              shape: 'inProcess',
              system: false,
              iconUrl: null,
              publicPath: '/furion/demo',
            },
            {
              pluginId: 'sys-consumer',
              name: 'Sys Consumer',
              version: '1.0.0',
              state: 'enabled',
              source: 'installed',
              slot: 'plugin',
              shape: 'inProcess',
              system: true,
              iconUrl: null,
              publicPath: null,
            },
          ],
        },
      },
    ]);
    renderDetail();

    await screen.findByRole('heading', { name: 'Demo' });
    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.actions.disable }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText('sys-consumer')).toBeInTheDocument();
    expect(within(dialog).getByLabelText(zhCN.plugins.confirm.cascadeDisableLabel)).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(within(dialog).getByText(zhCN.plugins.confirm.cascadeSystemPermission)).toBeInTheDocument();
  });

  it('卸载确认框在依赖者非空时可级联并保留删除数据选项', async () => {
    const requested = stubApi([
      { path: '/plugins/demo?confirmSystem', body: { plugins: ['demo', 'consumer'], state: 'uninstalling' } },
      ...routes(pluginDetail({ dependents: ['consumer'] })),
    ]);
    renderDetail();

    await screen.findByRole('heading', { name: 'Demo' });
    const menu = await openMoreMenu();
    await userEvent.click(within(menu).getByRole('menuitem', { name: zhCN.plugins.actions.uninstall }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText(zhCN.plugins.confirm.dependentsTitle)).toBeInTheDocument();
    expect(within(dialog).getByText(zhCN.plugins.confirm.uninstallRemoveDataLabel)).toBeInTheDocument();
    await userEvent.click(within(dialog).getByLabelText(zhCN.plugins.confirm.cascadeUninstallLabel));
    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.plugins.confirm.actionUninstall }));

    await waitFor(() =>
      expect(
        requested.some(
          (url) =>
            url.includes('/plugins/demo?confirmSystem') &&
            url.includes('removeData=false') &&
            url.includes('cascade=true'),
        ),
      ).toBe(true),
    );
  });

  it('端点表补充登录后访问语义', async () => {
    stubApi(routes(pluginDetail()));
    renderDetail();

    expect((await screen.findAllByText(zhCN.plugins.endpointAccessAuthenticated)).length).toBeGreaterThan(0);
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
    stubApi(
      routes(pluginDetail(), [
        { path: '/plugins/pending-restarts', body: [{ pluginId: 'demo', version: '1.1.0', reason: 'upgrade' }] },
        { path: '/plugins/pending-cleanup', body: [{ pluginId: 'demo' }] },
        { path: '/plugins/cleanup-dead-letters', body: [] },
        {
          path: '/plugins/residue',
          body: [{ pluginId: 'demo', status: 'clean', staleBackup: false, leaks: [], probes: [], suspectedCauses: [] }],
        },
      ]),
    );
    renderDetail();

    expect(await screen.findByRole('heading', { name: zhCN.plugins.runtimeTitle })).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.attention.reasonUpgrade)).toBeInTheDocument();
    expect(screen.getByText(zhCN.attention.nextRestartUpgrade)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.runtimeNextCleanup)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.runtimeNextResidueClean)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.runtime.restart })).toBeInTheDocument();
  });

  it('没有待重启、待清理与异常残留时不渲染运行状态条', async () => {
    stubApi(routes(pluginDetail()));
    renderDetail();

    await screen.findByRole('heading', { name: 'Demo' });
    await waitFor(() =>
      expect(screen.queryByRole('heading', { name: zhCN.plugins.runtimeTitle })).not.toBeInTheDocument(),
    );
  });

  it('详情展示根地址落点与端点安全约束', async () => {
    const base = pluginDetail();
    const endpoint = base.endpoints[0]!;
    const body = {
      ...base,
      deployment: { ...base.deployment, home: '/landing' },
      endpoints: [
        {
          ...endpoint,
          integrity: 'hmac-sha256',
          interopOnly: true,
          interopCallers: ['caller-plugin'],
          realms: ['host', 'self'],
        },
      ],
    };
    stubApi(routes(body));
    renderDetail();

    expect(await screen.findByRole('heading', { name: 'Demo' })).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.homeDestination)).toBeInTheDocument();
    expect(screen.getByText('/landing')).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.endpointSecurity)).toBeInTheDocument();
    expect(screen.getByText(`${zhCN.plugins.endpointIntegrity}: hmac-sha256`)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.endpointInteropOnly)).toBeInTheDocument();
    expect(screen.getByText(`${zhCN.plugins.endpointInteropCallers}: caller-plugin`)).toBeInTheDocument();
    expect(screen.getByText(`${zhCN.plugins.endpointRealms}: host, self`)).toBeInTheDocument();
  });
});

describe('插件详情清单入口', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    useTasks.setState({ tasks: [] });
    usePreferences.setState({ windowMode: false });
    useAppWindows.getState().closeAll();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    useTasks.setState({ tasks: [] });
    usePreferences.setState({ windowMode: false });
    useAppWindows.getState().closeAll();
  });

  it('在更多操作菜单点击清单打开只读清单对话框并展示基础清单原文', async () => {
    stubApi([
      {
        path: '/plugins/demo/manifest',
        body: {
          pluginId: 'demo',
          documents: [{ fileName: 'furion-plugin.json', culture: null, content: '{"id":"demo","name":"Demo"}' }],
        },
      },
      ...routes(pluginDetail()),
    ]);
    renderDetail();

    await screen.findByRole('heading', { name: 'Demo' });
    const menu = await openMoreMenu();
    expect(within(menu).queryByRole('button', { name: zhCN.plugins.actions.manifest })).not.toBeInTheDocument();
    const menuItems = within(menu).getAllByRole('menuitem');
    expect(menuItems[0]?.textContent).toContain(zhCN.plugins.actions.manifest);
    expect(menuItems[1]?.textContent).toContain(zhCN.plugins.actions.configure);
    await userEvent.click(within(menu).getByRole('menuitem', { name: zhCN.plugins.actions.manifest }));

    expect(await screen.findByRole('heading', { name: zhCN.plugins.manifest.title })).toBeInTheDocument();
    await waitFor(() => expect(document.body.textContent).toContain('"name": "Demo"'));
  });
});
