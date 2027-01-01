import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { AppsView } from '@/components/apps/AppsView';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { jsonResponse, stubApi } from '../support/api';
import { MAX_APP_SETTINGS_PINNED } from '@/lib/apps-settings-validation';
import { usePreferences } from '@/stores/preferences';
import { useAppWindows } from '@/stores/app-windows';
import { setQueryNavigator } from '@/lib/query';
import { PLUGIN_INSTALL_WINDOW_ID } from '@/lib/app-window';

const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});

const DEMO = {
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
};

const ACME = {
  ...DEMO,
  pluginId: 'acme',
  name: 'Acme Plugin',
  publicPath: '/furion/acme',
};

function stubPlugins(items: unknown[]): string[] {
  return stubApi([
    { path: '/plugins', body: { items } },
    { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '', plugins: [] } },
    { path: '/furion/demo', body: {} },
  ]);
}

function renderApps(appId: string | null = 'demo'): void {
  queryState.params = new URLSearchParams(appId === null ? '' : 'app=' + appId);
  renderWithIntl(<AppsView locale="zh-CN" />);
}

describe('应用工作区', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    usePreferences.setState({ appsView: 'grid', windowMode: false, railCollapsed: false });
    useAppWindows.getState().closeAll();
  });

  afterEach(() => {
    window.localStorage.clear();
    usePreferences.setState({ appsView: 'grid', windowMode: false, railCollapsed: false });
    useAppWindows.getState().closeAll();
    setQueryNavigator(null);
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('应用设置校验失败时显示原因并禁用保存', async () => {
    const requested = stubApi([
      { path: '/plugins', body: { items: [DEMO] } },
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '', plugins: [] } },
      {
        path: '/apps/settings',
        body: {
          pinnedPluginIds: [],
          groups: [{ name: '运维', pluginIds: ['demo'] }],
          ungroupedPluginIds: [],
          aliases: {},
        },
      },
    ]);
    renderApps(null);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.apps.openSettings }));
    const dialog = await screen.findByRole('dialog');
    await userEvent.clear(within(dialog).getByLabelText(zhCN.apps.settings.groupName));
    expect(await within(dialog).findByText(zhCN.apps.settings.groupNameRequired)).toBeInTheDocument();
    const save = within(dialog).getByRole('button', { name: zhCN.apps.settings.save });
    expect(save).toHaveAttribute('aria-disabled', 'true');
    const before = requested.filter((url) => url.includes('/apps/settings')).length;
    await userEvent.click(save);
    expect(requested.filter((url) => url.includes('/apps/settings')).length).toBe(before);
  });

  it('选中运行中插件时在 iframe 中打开前端地址', async () => {
    stubPlugins([DEMO]);
    renderApps();

    const frame = await screen.findByTitle('Demo');
    expect(frame.tagName.toLowerCase()).toBe('iframe');
    expect(frame).toHaveAttribute('src', '/furion/demo/');
    expect(screen.queryByRole('heading', { name: 'Demo' })).toBeNull();
    expect(screen.queryByRole('button', { name: zhCN.apps.clearSelection })).toBeNull();
  });

  it('未选择应用时展示应用总览，不渲染 iframe', async () => {
    stubPlugins([DEMO]);
    renderApps(null);

    expect(await screen.findByText(zhCN.apps.homeTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.apps.entriesTitle)).toBeInTheDocument();
    expect(screen.getByText('Demo')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.plugins.actions.viewDetail })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: '打开 Demo' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.apps.installTitle })).toBeInTheDocument();
    expect(screen.queryByTitle('Demo')).toBeNull();
  });

  it('总览点击安装插件与查看详情走客户端导航', async () => {
    const navigate = vi.fn();
    setQueryNavigator(navigate);
    stubPlugins([DEMO]);
    renderApps(null);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.apps.installTitle }));
    expect(navigate).toHaveBeenCalledWith('/zh-CN/plugins/?view=install');

    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.actions.viewDetail }));
    expect(navigate).toHaveBeenCalledWith('/zh-CN/plugins/?view=detail&id=demo');
  });

  it('多窗视图下点击安装插件打开内置安装窗口而非跳转', async () => {
    const navigate = vi.fn();
    setQueryNavigator(navigate);
    stubPlugins([DEMO]);
    usePreferences.setState({ windowMode: true });
    renderApps(null);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.apps.installTitle }));
    expect(useAppWindows.getState().windows.map((item) => item.pluginId)).toEqual([PLUGIN_INSTALL_WINDOW_ID]);
    expect(useAppWindows.getState().windows[0]?.name).toBe(zhCN.plugins.installTitle);
    expect(navigate).not.toHaveBeenCalled();
  });

  it('默认启用多窗视图，视图切换按钮中多窗视图排第一', async () => {
    usePreferences.setState({ appsView: 'grid', windowMode: true, railCollapsed: true });
    stubPlugins([DEMO]);
    renderApps(null);

    const windowButton = await screen.findByRole('button', { name: zhCN.apps.windowMode });
    const gridButton = screen.getByRole('button', { name: zhCN.apps.viewModeGrid });
    const compactButton = screen.getByRole('button', { name: zhCN.apps.viewModeCompact });
    expect(windowButton).toHaveAttribute('aria-pressed', 'true');
    expect(windowButton.compareDocumentPosition(gridButton) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(gridButton.compareDocumentPosition(compactButton) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(screen.getByRole('button', { name: '打开 Demo' })).toBeInTheDocument();
  });

  it('总览视图切换包含默认未选中的视窗模式', async () => {
    stubPlugins([DEMO]);
    renderApps(null);

    const toggle = await screen.findByRole('button', { name: zhCN.apps.windowMode });
    expect(toggle).toHaveAttribute('aria-pressed', 'false');
    expect(usePreferences.getState().windowMode).toBe(false);
  });

  it('切换到视窗模式后显示桌面图标布局，点击图标走多窗口', async () => {
    stubPlugins([DEMO, ACME]);
    renderApps(null);

    const toggle = await screen.findByRole('button', { name: zhCN.apps.windowMode });
    await userEvent.click(toggle);
    expect(usePreferences.getState().windowMode).toBe(true);
    expect(screen.queryByRole('heading', { name: zhCN.apps.pinnedTitle })).toBeNull();
    expect(screen.queryByRole('heading', { name: zhCN.apps.entriesTitle })).toBeNull();
    expect(screen.getByRole('button', { name: '打开 Demo' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: '打开 Acme Plugin' })).toBeInTheDocument();
    expect(screen.getByText('Demo')).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Demo' })).toBeNull();

    await userEvent.click(screen.getByRole('button', { name: '打开 Demo' }));
    expect(useAppWindows.getState().windows.map((item) => item.pluginId)).toEqual(['demo']);
    expect(new URLSearchParams(window.location.search).get('app')).toBeNull();
  });

  it('切换多窗视图时收起左侧导航，切回卡片视图后恢复', async () => {
    stubPlugins([DEMO]);
    renderApps(null);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.apps.windowMode }));
    expect(usePreferences.getState().railCollapsed).toBe(true);

    await userEvent.click(screen.getByRole('button', { name: zhCN.apps.viewModeGrid }));
    expect(usePreferences.getState().railCollapsed).toBe(false);
  });

  it('左侧导航原本已收起时，切回卡片视图保持收起', async () => {
    stubPlugins([DEMO]);
    usePreferences.setState({ railCollapsed: true });
    renderApps(null);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.apps.windowMode }));
    expect(usePreferences.getState().railCollapsed).toBe(true);

    await userEvent.click(screen.getByRole('button', { name: zhCN.apps.viewModeGrid }));
    expect(usePreferences.getState().railCollapsed).toBe(true);
  });

  it('从视窗模式切回卡片视图会关闭窗口并恢复卡片布局', async () => {
    stubPlugins([DEMO]);
    renderApps(null);

    await userEvent.click(await screen.findByRole('button', { name: zhCN.apps.windowMode }));
    await userEvent.click(screen.getByRole('button', { name: '打开 Demo' }));
    expect(useAppWindows.getState().windows.map((item) => item.pluginId)).toEqual(['demo']);

    await userEvent.click(screen.getByRole('button', { name: zhCN.apps.viewModeGrid }));
    expect(usePreferences.getState().windowMode).toBe(false);
    expect(useAppWindows.getState().windows).toEqual([]);
    expect(screen.getByRole('heading', { name: zhCN.apps.entriesTitle })).toBeInTheDocument();
  });

  it('视窗模式下带应用参数的地址自动转为多窗口', async () => {
    stubPlugins([DEMO]);
    usePreferences.setState({ windowMode: true });
    renderApps();

    await waitFor(() => {
      expect(useAppWindows.getState().windows.map((item) => item.pluginId)).toEqual(['demo']);
    });
  });

  it('应用总览可按名称或插件标识筛选应用', async () => {
    stubPlugins([DEMO, ACME]);
    renderApps(null);

    await screen.findByText('Demo');
    expect(screen.getByText('Acme Plugin')).toBeInTheDocument();

    await userEvent.type(screen.getByRole('searchbox'), 'acme');
    expect(screen.queryByText('Demo')).toBeNull();
    expect(screen.getByText('Acme Plugin')).toBeInTheDocument();

    await userEvent.clear(screen.getByRole('searchbox'));
    expect(screen.getByText('Demo')).toBeInTheDocument();
    expect(screen.getByText('Acme Plugin')).toBeInTheDocument();
  });

  it('总览默认使用卡片视图，安装按钮为强调主题且详情按钮带图标', async () => {
    stubPlugins([DEMO]);
    renderApps(null);

    expect(await screen.findByText('Demo')).toBeInTheDocument();
    const install = screen.getByRole('button', { name: zhCN.apps.installTitle });
    expect(install).toHaveAttribute('data-variant', 'primary');
    const detail = screen.getByRole('button', { name: zhCN.plugins.actions.viewDetail });
    expect(detail.querySelector('svg')).not.toBeNull();
    expect(screen.getByRole('button', { name: zhCN.apps.viewModeGrid })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.getByRole('button', { name: zhCN.apps.viewModeCompact })).toHaveAttribute('aria-pressed', 'false');
  });

  it('切换为简洁列表后整卡可打开应用，且视图状态写入浏览器偏好', async () => {
    stubPlugins([DEMO]);
    renderApps(null);

    await screen.findByText('Demo');
    await userEvent.click(screen.getByRole('button', { name: zhCN.apps.viewModeCompact }));

    expect(screen.getByRole('button', { name: zhCN.apps.viewModeCompact })).toHaveAttribute('aria-pressed', 'true');
    expect(screen.queryByRole('button', { name: zhCN.plugins.actions.viewDetail })).toBeNull();
    expect(screen.queryByRole('button', { name: zhCN.apps.openApp })).toBeNull();
    expect(screen.getByRole('button', { name: '打开 Demo' })).toBeInTheDocument();
    expect(document.querySelector('[data-size="lg"]')).not.toBeNull();

    const stored = window.localStorage.getItem('furion.sandbox.preferences');
    expect(stored).not.toBeNull();
    expect(JSON.parse(stored ?? '{}').state.appsView).toBe('compact');

    await userEvent.click(screen.getByRole('button', { name: '打开 Demo' }));
    expect(new URLSearchParams(window.location.search).get('app')).toBe('demo');
  });

  it('重新进入总览时沿用浏览器记忆的简洁视图', async () => {
    usePreferences.getState().setAppsView('compact');
    stubPlugins([DEMO]);
    renderApps(null);

    expect(await screen.findByRole('button', { name: '打开 Demo' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.plugins.actions.viewDetail })).toBeNull();
  });

  it('没有运行中应用时给出独立空态并引导打开插件工作区', async () => {
    stubPlugins([{ ...DEMO, state: 'disabled' }]);
    renderApps(null);

    expect(await screen.findByText(zhCN.apps.noAppsTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.apps.noAppsDescription)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.apps.installTitle })).toBeInTheDocument();
  });

  it('应用地址返回 HTTP 错误时显示错误态，不渲染空白 iframe', async () => {
    stubApi([
      { path: '/plugins', body: { items: [DEMO] } },
      { path: '/furion/demo', status: 404, body: {} },
    ]);
    renderApps();

    expect(await screen.findByText(zhCN.apps.frameErrorTitle)).toBeInTheDocument();
    expect(screen.getAllByText(/HTTP 404/).length).toBeGreaterThan(0);
    expect(screen.queryByTitle('Demo')).toBeNull();
  });

  it('选中不存在或不可用的应用时给出返回入口', async () => {
    stubPlugins([{ ...DEMO, publicPath: null }]);
    renderApps('missing');

    expect(await screen.findByText(zhCN.apps.unavailableTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.apps.unavailableDescription)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.apps.clearSelection })).toBeInTheDocument();
  });

  it('搜索同时过滤置顶应用与全部应用', async () => {
    stubApi([
      {
        path: '/apps/settings',
        body: { pinnedPluginIds: ['demo'], groups: [], ungroupedPluginIds: ['acme'], aliases: {} },
      },
      { path: '/plugins', body: { items: [DEMO, ACME] } },
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '', plugins: [] } },
    ]);
    renderApps(null);

    expect(await screen.findByText(zhCN.apps.pinnedTitle)).toBeInTheDocument();
    await userEvent.type(screen.getByRole('searchbox'), 'demo');
    expect(screen.queryByText(zhCN.apps.pinnedTitle)).toBeNull();
    expect(screen.getByText(zhCN.apps.searchResultsTitle)).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Demo' })).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Acme Plugin' })).toBeNull();
  });

  it('达到置顶数量上限时本地阻止保存并提示', async () => {
    const pinnedPluginIds = Array.from({ length: MAX_APP_SETTINGS_PINNED }, (_, index) => 'gone-' + index);
    const requested = stubApi([
      { path: '/apps/settings', body: { pinnedPluginIds, groups: [], ungroupedPluginIds: [], aliases: {} } },
      { path: '/plugins', body: { items: [DEMO] } },
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '', plugins: [] } },
    ]);
    renderApps(null);

    const pin = await screen.findByRole('button', {
      name: zhCN.apps.pinFor.replace('{name}', 'Demo'),
    });
    await userEvent.click(pin);
    expect(await screen.findByText(zhCN.apps.pinLimitTitle)).toBeInTheDocument();
    expect(
      screen.getByText(zhCN.apps.pinLimitDescription.replace('{limit}', String(MAX_APP_SETTINGS_PINNED))),
    ).toBeInTheDocument();
    expect(requested.filter((url) => url.includes('/apps/settings'))).toHaveLength(1);
  });

  it('置顶保存失败时在总览显示错误', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
        const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
        const method = init?.method ?? 'GET';
        if (url.includes('/apps/settings')) {
          if (method === 'PUT') return jsonResponse({ code: 'test.failure', detail: 'pin failed' }, 500);
          return jsonResponse({ pinnedPluginIds: [], groups: [], ungroupedPluginIds: [], aliases: {} });
        }
        if (url.includes('/plugins')) return jsonResponse({ items: [DEMO] });
        if (url.includes('/frontend')) return jsonResponse({ apiPrefix: '/furion', brainVersion: '', plugins: [] });
        return jsonResponse({ code: 'test.not_found' }, 404);
      }),
    );
    renderApps(null);

    const pin = await screen.findByRole('button', {
      name: zhCN.apps.pinFor.replace('{name}', 'Demo'),
    });
    await userEvent.click(pin);
    expect(await screen.findByText(zhCN.errors.server.message)).toBeInTheDocument();
  });

  it('应用设置初始读取失败时隐藏管理入口并显示错误与重试', async () => {
    stubApi([
      { path: '/apps/settings', status: 503, body: { code: 'host.unavailable', detail: 'settings unavailable' } },
      { path: '/plugins', body: { items: [DEMO] } },
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '', plugins: [] } },
    ]);
    renderApps(null);

    expect(await screen.findByText('Demo')).toBeInTheDocument();
    expect(await screen.findByText(zhCN.errors.unavailable.message)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.retry })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.apps.openSettings })).toBeNull();
    expect(screen.queryByRole('button', { name: zhCN.apps.pinFor.replace('{name}', 'Demo') })).toBeNull();
  });

  it('只读账号读取应用设置失败时同样显示错误与重试', async () => {
    signIn({ settingsManage: false });
    stubApi([
      { path: '/apps/settings', status: 503, body: { code: 'host.unavailable', detail: 'settings unavailable' } },
      { path: '/plugins', body: { items: [DEMO] } },
      { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '', plugins: [] } },
    ]);
    renderApps(null);

    expect(await screen.findByText('Demo')).toBeInTheDocument();
    expect(await screen.findByText(zhCN.errors.unavailable.message)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.retry })).toBeInTheDocument();
  });

  it('插件列表失败时显示可重试错误态', async () => {
    stubApi([{ path: '/plugins', status: 500, body: { code: 'server_error', detail: 'boom' } }]);
    renderApps(null);

    expect(await screen.findByText(zhCN.errors.server.message)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.retry })).toBeInTheDocument();
  });
});
