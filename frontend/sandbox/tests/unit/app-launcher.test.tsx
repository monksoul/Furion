import { act, fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { AppWindowHost } from '@/components/apps/AppWindowHost';
import { CommandBar } from '@/components/shell/CommandBar';
import { LocationProvider } from '@/lib/location';
import type { PluginApp } from '@/lib/apps';
import { useAppWindows } from '@/stores/app-windows';
import { usePreferences } from '@/stores/preferences';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

vi.mock('next/navigation', () => ({
  useRouter: () => ({ push: vi.fn() }),
  usePathname: () => '/zh-CN/overview/',
}));

const DEMO: PluginApp = {
  pluginId: 'demo',
  name: 'Demo',
  version: '1.0.0',
  iconUrl: null,
  installedAtUtc: null,
  url: '/furion/demo/',
};
const ACME: PluginApp = { ...DEMO, pluginId: 'acme', name: 'Acme', url: '/furion/acme/' };
const GAMMA: PluginApp = { ...DEMO, pluginId: 'gamma', name: 'Gamma', url: '/furion/gamma/' };
const DELTA: PluginApp = { ...DEMO, pluginId: 'delta', name: 'Delta', url: '/furion/delta/' };
const APPS = [DEMO, ACME, GAMMA, DELTA];

const PLUGIN_ROWS = APPS.map((app) => ({
  pluginId: app.pluginId,
  name: app.name,
  version: app.version,
  state: 'enabled',
  source: 'installed',
  slot: 'plugin',
  shape: 'inProcess',
  system: false,
  iconUrl: null,
  publicPath: app.url.slice(0, -1),
}));

const BOOTSTRAP_ROUTE = { path: '/frontend', body: { apiPrefix: '/furion', brainVersion: '6.0.0', plugins: [] } };
const PLUGINS_ROUTE = { path: '/plugins', body: { items: PLUGIN_ROWS } };
const SETTINGS_ROUTE = {
  path: '/apps/settings',
  body: { pinnedPluginIds: [], groups: [], ungroupedPluginIds: [], aliases: {} },
};

function renderHost(): void {
  renderWithIntl(
    <LocationProvider>
      <AppWindowHost locale="zh-CN" />
    </LocationProvider>,
  );
}

function dockButtonLabels(): Array<string | null> {
  const dock = document.querySelector<HTMLElement>('[data-app-window-dock]');
  if (dock === null) return [];
  return within(dock)
    .getAllByRole('button')
    .map((button) => button.getAttribute('aria-label'));
}

function launcherIndex(): number {
  return dockButtonLabels().indexOf(zhCN.commandBar.appLauncher);
}

async function openLauncherMenu(): Promise<HTMLElement> {
  fireEvent.contextMenu(await screen.findByRole('button', { name: zhCN.commandBar.appLauncher }));
  return screen.findByRole('menu');
}

describe('多窗底部停靠栏应用启动器', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    usePreferences.setState({ windowMode: true, railCollapsed: false });
    useAppWindows.setState({ bounds: {} });
    useAppWindows.getState().closeAll();
    window.history.replaceState({}, '', '/zh-CN/overview/');
    stubApi([BOOTSTRAP_ROUTE, PLUGINS_ROUTE, SETTINGS_ROUTE]);
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    usePreferences.setState({ windowMode: false, railCollapsed: false });
    useAppWindows.setState({ bounds: {} });
    useAppWindows.getState().closeAll();
  });

  it('无窗口时在停靠栏靠右显示启动器，点击应用直接打开窗口', async () => {
    renderHost();

    const dock = await screen.findByRole('toolbar', { name: zhCN.apps.windowDockLabel });
    const trigger = await within(dock).findByRole('button', { name: zhCN.commandBar.appLauncher });
    await userEvent.click(trigger);

    const dialog = await screen.findByRole('dialog', { name: zhCN.commandBar.appLauncher });
    expect(await within(dialog).findByText(zhCN.apps.allApps)).toBeInTheDocument();
    expect(within(dialog).getByText(String(APPS.length))).toBeInTheDocument();
    const tile = await within(dialog).findByRole('button', { name: zhCN.apps.openAppFor.replace('{name}', 'Demo') });
    await userEvent.click(tile);

    expect(useAppWindows.getState().windows.map((item) => item.pluginId)).toEqual(['demo']);
    expect(useAppWindows.getState().activePluginId).toBe('demo');
    expect(screen.queryByRole('dialog', { name: zhCN.commandBar.appLauncher })).toBeNull();
  });

  it('已打开的应用在全部应用浮层显示打开角标', async () => {
    renderHost();
    act(() => useAppWindows.getState().openApp(DEMO));
    await waitFor(() => expect(document.querySelectorAll('.dp-window')).toHaveLength(1));

    const dock = await screen.findByRole('toolbar', { name: zhCN.apps.windowDockLabel });
    await userEvent.click(await within(dock).findByRole('button', { name: zhCN.commandBar.appLauncher }));
    const dialog = await screen.findByRole('dialog', { name: zhCN.commandBar.appLauncher });

    const badges = within(dialog).getAllByRole('img', { name: zhCN.apps.windowOpenBadge });
    expect(badges).toHaveLength(1);
    expect(badges[0]?.closest('[data-app-launcher-tile]')?.textContent).toContain('Demo');
  });

  it('打开窗口时启动器始终处于停靠栏最右侧，新窗口在最左侧', async () => {
    renderHost();
    await screen.findByRole('button', { name: zhCN.commandBar.appLauncher });
    expect(launcherIndex()).toBe(dockButtonLabels().length - 1);

    for (const [index, app] of APPS.entries()) {
      act(() => useAppWindows.getState().openApp(app));
      await waitFor(() => expect(document.querySelectorAll('.dp-window')).toHaveLength(index + 1));
      const expectedLabels = [
        zhCN.apps.minimizeWindowFor.replace('{name}', app.name),
        ...APPS.slice(0, index)
          .reverse()
          .map((item) => zhCN.apps.focusWindowFor.replace('{name}', item.name)),
        zhCN.commandBar.appLauncher,
      ];
      await waitFor(() => expect(dockButtonLabels()).toEqual(expectedLabels));
    }
  });

  it('无窗口时启动器右键菜单仅禁用最小化所有与关闭所有', async () => {
    renderHost();
    const menu = await openLauncherMenu();

    expect(within(menu).getByRole('menuitem', { name: zhCN.apps.minimizeAllWindows })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(within(menu).getByRole('menuitem', { name: zhCN.apps.closeAllWindows })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(within(menu).getByRole('menuitem', { name: zhCN.apps.openAllWindows })).not.toHaveAttribute(
      'aria-disabled',
      'true',
    );
  });

  it('部分窗口最小化且部分未打开时打开所有恢复并补齐窗口', async () => {
    renderHost();
    act(() => {
      useAppWindows.getState().openApp(DEMO);
      useAppWindows.getState().openApp(ACME);
    });
    await waitFor(() => expect(document.querySelectorAll('.dp-window')).toHaveLength(2));

    let menu = await openLauncherMenu();
    await userEvent.click(within(menu).getByRole('menuitem', { name: zhCN.apps.minimizeAllWindows }));
    await waitFor(() => expect(useAppWindows.getState().minimizedPluginIds).toHaveLength(2));

    await waitFor(() => expect(screen.queryByRole('menu')).toBeNull());
    menu = await openLauncherMenu();
    await userEvent.click(within(menu).getByRole('menuitem', { name: zhCN.apps.openAllWindows }));
    await waitFor(() => expect(useAppWindows.getState().windows).toHaveLength(4));
    await waitFor(() => expect(document.querySelectorAll('.dp-window')).toHaveLength(4));
    expect(useAppWindows.getState().minimizedPluginIds).toEqual([]);
  });

  it('启动器右键菜单支持打开所有、最小化所有与关闭所有', async () => {
    renderHost();
    let menu = await openLauncherMenu();
    await userEvent.click(within(menu).getByRole('menuitem', { name: zhCN.apps.openAllWindows }));
    await waitFor(() => expect(useAppWindows.getState().windows).toHaveLength(4));
    await waitFor(() => expect(document.querySelectorAll('.dp-window')).toHaveLength(4));
    expect(launcherIndex()).toBe(dockButtonLabels().length - 1);

    await waitFor(() => expect(screen.queryByRole('menu')).toBeNull());
    menu = await openLauncherMenu();
    expect(within(menu).getByRole('menuitem', { name: zhCN.apps.openAllWindows })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(within(menu).getByRole('menuitem', { name: zhCN.apps.minimizeAllWindows })).not.toHaveAttribute(
      'aria-disabled',
      'true',
    );
    await userEvent.click(within(menu).getByRole('menuitem', { name: zhCN.apps.minimizeAllWindows }));
    await waitFor(() => expect(useAppWindows.getState().minimizedPluginIds).toHaveLength(4));

    await waitFor(() => expect(screen.queryByRole('menu')).toBeNull());
    menu = await openLauncherMenu();
    expect(within(menu).getByRole('menuitem', { name: zhCN.apps.minimizeAllWindows })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(within(menu).getByRole('menuitem', { name: zhCN.apps.openAllWindows })).not.toHaveAttribute(
      'aria-disabled',
      'true',
    );
    await userEvent.click(within(menu).getByRole('menuitem', { name: zhCN.apps.openAllWindows }));
    await waitFor(() => expect(useAppWindows.getState().minimizedPluginIds).toEqual([]));
    await waitFor(() => expect(useAppWindows.getState().activePluginId).not.toBeNull());
    expect(useAppWindows.getState().windows).toHaveLength(4);
    expect(screen.queryByRole('button', { name: zhCN.apps.restoreWindowFor.replace('{name}', 'Demo') })).toBeNull();

    await waitFor(() => expect(screen.queryByRole('menu')).toBeNull());
    menu = await openLauncherMenu();
    expect(within(menu).getByRole('menuitem', { name: zhCN.apps.openAllWindows })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    await userEvent.click(within(menu).getByRole('menuitem', { name: zhCN.apps.closeAllWindows }));
    await waitFor(() => expect(useAppWindows.getState().windows).toEqual([]));
    expect(document.querySelector('[data-app-window-dock]')).not.toBeNull();

    await waitFor(() => expect(screen.queryByRole('menu')).toBeNull());
    menu = await openLauncherMenu();
    expect(within(menu).getByRole('menuitem', { name: zhCN.apps.minimizeAllWindows })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(within(menu).getByRole('menuitem', { name: zhCN.apps.closeAllWindows })).toHaveAttribute(
      'aria-disabled',
      'true',
    );
    expect(within(menu).getByRole('menuitem', { name: zhCN.apps.openAllWindows })).not.toHaveAttribute(
      'aria-disabled',
      'true',
    );
  });

  it('应用分组也显示启动器与停靠栏', async () => {
    window.history.replaceState({}, '', '/zh-CN/apps/');
    renderHost();

    const dock = await screen.findByRole('toolbar', { name: zhCN.apps.windowDockLabel });
    const launcher = await within(dock).findByRole('button', { name: zhCN.commandBar.appLauncher });
    await userEvent.click(launcher);

    expect(await screen.findByRole('dialog', { name: zhCN.commandBar.appLauncher })).toBeInTheDocument();
  });

  it('关闭多窗视图时不显示停靠栏与启动器', async () => {
    usePreferences.setState({ windowMode: false });
    renderHost();

    await waitFor(() => expect(document.querySelector('[data-app-window-dock]')).toBeNull());
    expect(screen.queryByRole('button', { name: zhCN.commandBar.appLauncher })).toBeNull();
  });

  it('没有可用应用插件时不显示停靠栏与启动器', async () => {
    stubApi([BOOTSTRAP_ROUTE, { path: '/plugins', body: { items: [] } }, SETTINGS_ROUTE]);
    renderHost();

    await waitFor(() => expect(document.querySelector('[data-app-window-dock]')).toBeNull());
    expect(screen.queryByRole('button', { name: zhCN.commandBar.appLauncher })).toBeNull();
  });

  it('顶栏品牌标识指向应用页面', async () => {
    renderWithIntl(
      <LocationProvider>
        <CommandBar locale="zh-CN" />
      </LocationProvider>,
    );

    const brand = await screen.findByRole('link', { name: /Furion Sandbox/ });
    expect(brand).toHaveAttribute('href', '/zh-CN/apps/');
  });
});
