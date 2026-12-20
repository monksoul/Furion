import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { AppFrameMenu } from '@/components/shell/command-bar/AppFrameMenu';
import { APP_FRAME_REFRESH_EVENT } from '@/lib/apps';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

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

function renderMenu(pluginId = 'demo'): void {
  renderWithIntl(<AppFrameMenu locale="zh-CN" pluginId={pluginId} />);
}

const moreTrigger = (): HTMLElement => screen.getByRole('button', { name: /更多操作/ });

async function openMenu(): Promise<HTMLElement> {
  await userEvent.click(moreTrigger());
  return screen.findByRole('menu');
}

describe('应用 iframe 更多操作菜单', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    stubApi([
      { path: '/plugins', body: { items: [DEMO] } },
      { path: '/furion/demo', body: {} },
    ]);
  });

  afterEach(() => {
    window.localStorage.clear();
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('触发器以当前插件命名，提供查看详情、刷新与在新标签页打开', async () => {
    renderMenu();

    const menu = await openMenu();
    expect(within(menu).getByRole('menuitem', { name: zhCN.plugins.actions.viewDetail })).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: zhCN.common.refresh })).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: zhCN.common.openInNewTab })).toBeInTheDocument();
  });

  it('查看详情指向插件详情地址', async () => {
    renderMenu();
    const menu = await openMenu();
    const item = within(menu).getByRole('menuitem', { name: zhCN.plugins.actions.viewDetail });
    expect(item.closest('a')).toHaveAttribute('href', '/zh-CN/plugins/?view=detail&id=demo');
  });

  it('在新标签页打开指向插件前端地址并在新标签打开', async () => {
    renderMenu();
    const menu = await openMenu();
    const item = within(menu).getByRole('menuitem', { name: zhCN.common.openInNewTab });
    const link = item.closest('a');
    expect(link).toHaveAttribute('href', '/furion/demo/');
    expect(link).toHaveAttribute('target', '_blank');
  });

  it('刷新派发应用 iframe 刷新事件', async () => {
    renderMenu();
    const handler = vi.fn();
    window.addEventListener(APP_FRAME_REFRESH_EVENT, handler);

    const menu = await openMenu();
    await userEvent.click(within(menu).getByRole('menuitem', { name: zhCN.common.refresh }));

    expect(handler).toHaveBeenCalledTimes(1);
    window.removeEventListener(APP_FRAME_REFRESH_EVENT, handler);
  });

  it('未知插件时在新标签页打开不可用', async () => {
    renderMenu('missing');
    const menu = await openMenu();
    const item = within(menu).getByRole('menuitem', { name: zhCN.common.openInNewTab });
    expect(item).toHaveAttribute('aria-disabled', 'true');
  });
});
