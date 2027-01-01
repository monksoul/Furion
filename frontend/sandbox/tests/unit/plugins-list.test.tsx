import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import type { PluginRow } from '@/lib/api/schemas';
import { PluginsListPanel } from '@/components/plugins/PluginsListPanel';
import { setRequestCulture } from '@/lib/api/culture';
import { useTasks } from '@/stores/tasks';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

vi.mock('@/components/plugins/plugin-icon.stylex', () => ({ pluginIconTile: {} }));

const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});

const ITEMS: PluginRow[] = [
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
    pluginId: 'devkit',
    name: 'DevKit',
    version: '1.1.0',
    state: 'failed',
    source: 'developer',
    slot: 'admin',
    shape: 'inProcess',
    system: false,
    iconUrl: null,
    publicPath: null,
  },
];
const PLUGIN_LIST = { items: ITEMS };

const SYSTEM_ITEMS: PluginRow[] = [
  {
    pluginId: 'sys',
    name: 'Sys',
    version: '2.0.0',
    state: 'enabled',
    source: 'installed',
    slot: 'admin',
    shape: 'inProcess',
    system: true,
    iconUrl: null,
    publicPath: null,
  },
];

const originalMatchMedia = window.matchMedia;

function stubDesktop(): void {
  window.matchMedia = ((query: string) => ({
    matches: true,
    media: query,
    onchange: null,
    addEventListener: () => {},
    removeEventListener: () => {},
    addListener: () => {},
    removeListener: () => {},
    dispatchEvent: () => false,
  })) as typeof window.matchMedia;
}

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

function moreLabel(name: string): string {
  return zhCN.plugins.actions.moreFor.replace('{name}', name);
}

async function openRowMenu(name: string): Promise<HTMLElement> {
  await screen.findByText(name);
  await userEvent.click(screen.getByRole('button', { name: moreLabel(name) }));
  return screen.findByRole('menu');
}

function menuItemName(label: string): RegExp {
  return new RegExp('^' + label);
}

describe('插件列表', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    queryState.params = new URLSearchParams();
    useTasks.setState({ tasks: [] });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    setRequestCulture(null);
    useTasks.setState({ tasks: [] });
    window.matchMedia = originalMatchMedia;
  });

  it('窄屏使用列表形态，点击行进入详情', async () => {
    stubNarrow();
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    const onSelect = vi.fn();
    renderWithIntl(<PluginsListPanel onSelect={onSelect} />);

    expect(await screen.findByText('Demo')).toBeInTheDocument();
    expect(screen.getByText('DevKit')).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole('table')).toBeNull());

    await userEvent.click(screen.getByText('Demo'));
    expect(onSelect).toHaveBeenCalledWith('demo');
  });

  it('双栏形态高亮当前选中项', async () => {
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    renderWithIntl(<PluginsListPanel variant="panel" selectedId="demo" onSelect={vi.fn()} />);

    expect(await screen.findByText('Demo')).toBeInTheDocument();
    const current = document.querySelectorAll('[aria-current="true"]');
    expect(current).toHaveLength(1);
    expect(current[0]?.textContent).toContain('Demo');
  });

  it('桌面整页形态渲染表格，动作菜单里可以查看详情', async () => {
    stubDesktop();
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    const onSelect = vi.fn();
    renderWithIntl(<PluginsListPanel onSelect={onSelect} />);

    expect(await screen.findByRole('table')).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.table.plugin)).toBeInTheDocument();
    expect(screen.getByText('/furion/demo')).toBeInTheDocument();

    const menu = await openRowMenu('Demo');
    await userEvent.click(within(menu).getByRole('menuitem', { name: zhCN.plugins.actions.viewDetail }));
    expect(onSelect).toHaveBeenCalledWith('demo');
  });

  it('动作菜单不含清单与配置项', async () => {
    stubDesktop();
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    renderWithIntl(<PluginsListPanel onSelect={vi.fn()} />);

    const menu = await openRowMenu('Demo');
    expect(within(menu).queryByRole('menuitem', { name: zhCN.plugins.actions.manifest })).not.toBeInTheDocument();
    expect(within(menu).queryByRole('menuitem', { name: zhCN.plugins.actions.configure })).not.toBeInTheDocument();
  });

  it('地址筛选生效并显示结果数量', async () => {
    queryState.params = new URLSearchParams('state=failed');
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    renderWithIntl(<PluginsListPanel onSelect={vi.fn()} />);

    expect(await screen.findByText('DevKit')).toBeInTheDocument();
    expect(screen.queryByText('Demo')).toBeNull();
    expect(screen.getByText(/1 个插件/)).toBeInTheDocument();
  });

  it('搜索输入经过 250ms 防抖后才写入地址', async () => {
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    const replaceState = vi.spyOn(window.history, 'replaceState');
    renderWithIntl(<PluginsListPanel onSelect={vi.fn()} />);

    await screen.findByText('Demo');
    const input = screen.getByLabelText(zhCN.plugins.searchPlaceholder);
    await userEvent.type(input, 'demo');

    await waitFor(() => {
      const urls = replaceState.mock.calls.map((call) => String(call[2]));
      expect(urls.some((url) => url.includes('q=demo'))).toBe(true);
    });
    expect(input).toHaveValue('demo');
  });

  it('空列表显示安装引导空态', async () => {
    stubApi([{ path: '/plugins', body: { items: [] } }]);
    renderWithIntl(<PluginsListPanel onSelect={vi.fn()} />);

    expect(await screen.findByText(zhCN.plugins.noPlugins)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.noPluginsDescription)).toBeInTheDocument();
  });

  it('加载失败显示可重试错误态', async () => {
    stubApi([{ path: '/plugins', body: { code: 'authentication.forbidden', detail: 'denied' }, status: 403 }]);
    renderWithIntl(<PluginsListPanel onSelect={vi.fn()} />);

    expect(await screen.findByText(zhCN.errors.forbidden.message)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.retry })).toBeInTheDocument();
  });

  it('插件列表请求带上界面语言，供宿主本地化清单文案', async () => {
    setRequestCulture('zh-CN');
    const requested = stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    renderWithIntl(<PluginsListPanel onSelect={vi.fn()} />);

    await screen.findByText('Demo');
    expect(requested.some((url) => url.includes('/plugins?culture=zh-CN'))).toBe(true);
  });
});

describe('插件列表行内动作', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    queryState.params = new URLSearchParams();
    useTasks.setState({ tasks: [] });
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    useTasks.setState({ tasks: [] });
    window.matchMedia = originalMatchMedia;
  });

  it('打开菜单不触发整行进详情，菜单项按状态给出可用动作', async () => {
    stubNarrow();
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    const onSelect = vi.fn();
    renderWithIntl(<PluginsListPanel onSelect={onSelect} />);

    const menu = await openRowMenu('Demo');
    expect(onSelect).not.toHaveBeenCalled();
    expect(
      within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.disable) }),
    ).not.toHaveAttribute('aria-disabled', 'true');
    expect(within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.enable) })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.reload) })).not.toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(
      within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.uninstall) }),
    ).not.toHaveAttribute('aria-disabled', 'true');
  });

  it('禁用、重载、卸载先弹确认框，确认后复用生命周期任务提交', async () => {
    stubNarrow();
    const requested = stubApi([
      { path: '/plugins/demo/disable', body: { plugins: ['demo'], state: 'completed' } },
      { path: '/plugins', body: PLUGIN_LIST },
    ]);
    const onSelect = vi.fn();
    renderWithIntl(<PluginsListPanel onSelect={onSelect} />);

    const menu = await openRowMenu('Demo');
    await userEvent.click(within(menu).getByRole('menuitem', { name: zhCN.plugins.actions.disable }));

    expect(onSelect).not.toHaveBeenCalled();
    expect(await screen.findByText(/禁用 Demo/)).toBeInTheDocument();
    expect(onDisabledConfirmation()).toBe(true);
    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.confirm.actionDisable }));

    await waitFor(() => expect(useTasks.getState().tasks.some((task) => task.kind === 'disable')).toBe(true));
    expect(requested.some((url) => url.includes('/plugins/demo/disable?confirmSystem=false'))).toBe(true);
    expect(requested.some((url) => url.includes('cascade=false'))).toBe(true);
  });

  it('列表行带依赖者时重载禁用，禁用确认框可级联', async () => {
    stubNarrow();
    const requested = stubApi([
      { path: '/plugins/demo/disable', body: { plugins: ['demo', 'consumer'], state: 'completed' } },
      {
        path: '/plugins',
        body: { items: [{ ...ITEMS[0], dependents: ['consumer'] }] },
      },
    ]);
    renderWithIntl(<PluginsListPanel onSelect={vi.fn()} />);

    const menu = await openRowMenu('Demo');
    expect(within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.reload) })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(within(menu).getAllByText(zhCN.plugins.pluginActionReasonDependents).length).toBeGreaterThan(0);

    await userEvent.click(within(menu).getByRole('menuitem', { name: zhCN.plugins.actions.disable }));
    const dialog = await screen.findByRole('dialog');
    expect(within(dialog).getByText(zhCN.plugins.confirm.dependentsTitle)).toBeInTheDocument();
    expect(within(dialog).getByText('consumer')).toBeInTheDocument();
    await userEvent.click(within(dialog).getByLabelText(zhCN.plugins.confirm.cascadeDisableLabel));
    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.plugins.confirm.actionDisable }));

    await waitFor(() => expect(requested.some((url) => url.includes('/plugins/demo/disable'))).toBe(true));
    expect(requested.some((url) => url.includes('cascade=true'))).toBe(true);
  });

  it('动作菜单可通过键盘打开并用 Esc 关闭', async () => {
    stubNarrow();
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    renderWithIntl(<PluginsListPanel onSelect={vi.fn()} />);

    await screen.findByText('Demo');
    const trigger = screen.getByRole('button', { name: moreLabel('Demo') });
    expect(trigger).toHaveAttribute('aria-haspopup', 'menu');
    trigger.focus();
    await userEvent.keyboard('{Enter}');
    expect(await screen.findByRole('menu')).toBeInTheDocument();

    await userEvent.keyboard('{Escape}');
    await waitFor(() => expect(screen.queryByRole('menu')).toBeNull());
  });

  it('系统插件缺少信任权限时破坏性菜单项显示为禁用并给出原因', async () => {
    signIn({ pluginsTrust: false, pluginsManage: false });
    stubNarrow();
    stubApi([{ path: '/plugins', body: { items: SYSTEM_ITEMS } }]);
    renderWithIntl(<PluginsListPanel onSelect={vi.fn()} />);

    const menu = await openRowMenu('Sys');
    expect(within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.disable) })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.uninstall) })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(within(menu).getAllByText(zhCN.plugins.pluginActionReasonSystemTrust).length).toBeGreaterThan(0);
  });

  it('开发模式插件的生命周期菜单项全部禁用并说明来源限制', async () => {
    stubNarrow();
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    renderWithIntl(<PluginsListPanel onSelect={vi.fn()} />);

    const menu = await openRowMenu('DevKit');
    for (const label of [
      zhCN.plugins.actions.enable,
      zhCN.plugins.actions.disable,
      zhCN.plugins.actions.reload,
      zhCN.plugins.actions.upgrade,
      zhCN.plugins.actions.uninstall,
    ]) {
      expect(within(menu).getByRole('menuitem', { name: menuItemName(label) })).toHaveAttribute(
        'aria-disabled',
        'true',
      );
    }
    expect(within(menu).getAllByText(zhCN.plugins.pluginActionReasonDeveloper).length).toBeGreaterThan(0);
  });

  it('缺少动作权限时菜单项直接隐藏而不是禁用', async () => {
    signIn({ pluginsDisable: false, pluginsReload: false });
    stubNarrow();
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    renderWithIntl(<PluginsListPanel onSelect={vi.fn()} />);

    const menu = await openRowMenu('Demo');
    expect(within(menu).queryByRole('menuitem', { name: zhCN.plugins.actions.disable })).toBeNull();
    expect(within(menu).queryByRole('menuitem', { name: zhCN.plugins.actions.reload })).toBeNull();
    expect(within(menu).getByRole('menuitem', { name: zhCN.plugins.actions.uninstall })).toBeInTheDocument();
  });
});

describe('插件列表搜索重置与桌面行点击', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    queryState.params = new URLSearchParams();
    useTasks.setState({ tasks: [] });
    window.history.replaceState({}, '', '/zh-CN/plugins/');
  });

  afterEach(() => {
    window.history.replaceState({}, '', '/zh-CN/plugins/');
    vi.unstubAllGlobals();
    resetConsoleSession();
    useTasks.setState({ tasks: [] });
    window.matchMedia = originalMatchMedia;
  });

  it('重置筛选清空搜索后不会被防抖写回地址', async () => {
    stubNarrow();
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    renderWithIntl(<PluginsListPanel onSelect={vi.fn()} />);

    await screen.findByText('Demo');
    const input = screen.getByLabelText(zhCN.plugins.searchPlaceholder);
    await userEvent.type(input, 'demo');
    await waitFor(() => expect(new URLSearchParams(window.location.search).get('q')).toBe('demo'));

    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.resetFilters }));
    await waitFor(() => expect(input).toHaveValue(''));
    expect(new URLSearchParams(window.location.search).get('q')).toBeNull();

    await new Promise((resolve) => window.setTimeout(resolve, 350));
    expect(input).toHaveValue('');
    expect(new URLSearchParams(window.location.search).get('q')).toBeNull();
  });

  it('桌面表格点击行进入详情，点击动作菜单不触发行点击', async () => {
    stubDesktop();
    stubApi([{ path: '/plugins', body: PLUGIN_LIST }]);
    const onSelect = vi.fn();
    renderWithIntl(<PluginsListPanel onSelect={onSelect} />);

    expect(await screen.findByRole('table')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: moreLabel('Demo') }));
    expect(await screen.findByRole('menu')).toBeInTheDocument();
    expect(onSelect).not.toHaveBeenCalled();

    await userEvent.keyboard('{Escape}');
    await waitFor(() => expect(screen.queryByRole('menu')).toBeNull());
    await userEvent.click(screen.getByText('demo · 1.0.0'));
    expect(onSelect).toHaveBeenCalledWith('demo');
  });

  it('列表只订阅一次待重启台账，并据此禁用重载动作', async () => {
    stubNarrow();
    const requested = stubApi([
      { path: '/plugins/pending-restarts', body: [{ pluginId: 'demo', version: '1.0.0', reason: 'disable' }] },
      { path: '/plugins', body: PLUGIN_LIST },
    ]);
    renderWithIntl(<PluginsListPanel onSelect={vi.fn()} />);

    const menu = await openRowMenu('Demo');
    expect(within(menu).getByRole('menuitem', { name: menuItemName(zhCN.plugins.actions.reload) })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(requested.filter((url) => url.includes('/plugins/pending-restarts'))).toHaveLength(1);
  });
});

function onDisabledConfirmation(): boolean {
  return screen.queryByRole('button', { name: zhCN.plugins.confirm.actionDisable }) !== null;
}
