import { screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { PluginsView } from '@/components/plugins/PluginsView';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});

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

describe('插件工作区权限入口', () => {
  beforeEach(() => {
    applyTestTokens();
    stubDesktop();
    queryState.params = new URLSearchParams();
    signIn();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    window.matchMedia = originalMatchMedia;
  });

  it('仅有 plugins.install 权限时可打开安装视图且不请求插件列表', async () => {
    signIn({ pluginsView: false, pluginsInstall: true });
    queryState.params = new URLSearchParams('view=install');
    const requested = stubApi([{ path: '/plugins', body: { items: [] } }]);
    renderWithIntl(<PluginsView locale="zh-CN" />);

    expect(await screen.findByRole('heading', { name: zhCN.plugins.installTitle })).toBeInTheDocument();
    expect(screen.queryByText(zhCN.forbidden.title)).toBeNull();
    expect(requested.some((url) => url.includes('/plugins'))).toBe(false);
  });

  it('缺少 plugins.view 又无安装权限时仍显示无权访问', async () => {
    signIn({ pluginsView: false, pluginsInstall: false });
    queryState.params = new URLSearchParams('view=install');
    stubApi([]);
    renderWithIntl(<PluginsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.forbidden.title)).toBeInTheDocument();
  });

  it('仅有 plugins.upgrade 权限时可打开升级视图且不请求插件列表', async () => {
    signIn({ pluginsView: false, pluginsUpgrade: true });
    queryState.params = new URLSearchParams('view=upgrade&id=demo');
    const requested = stubApi([{ path: '/plugins', body: { items: [] } }]);
    renderWithIntl(<PluginsView locale="zh-CN" />);

    expect(await screen.findByRole('heading', { name: zhCN.plugins.upgradeTitle })).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.upgradeForm.targetId.replace('{id}', 'demo'))).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.upgradeForm.targetUnavailable)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.forbidden.title)).toBeNull();
    expect(requested.some((url) => url.includes('/plugins'))).toBe(false);
  });

  it('缺少 plugins.view 且没有升级权限时升级视图显示无权访问', async () => {
    signIn({ pluginsView: false, pluginsUpgrade: false });
    queryState.params = new URLSearchParams('view=upgrade&id=demo');
    stubApi([]);
    renderWithIntl(<PluginsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.forbidden.title)).toBeInTheDocument();
  });

  it('升级视图缺少目标标识时提示缺少升级目标而不是请求插件列表', async () => {
    signIn({ pluginsView: true, pluginsUpgrade: true });
    queryState.params = new URLSearchParams('view=upgrade');
    const requested = stubApi([{ path: '/plugins', body: { items: [] } }]);
    renderWithIntl(<PluginsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.plugins.upgradeForm.targetMissing)).toBeInTheDocument();
    expect(requested.some((url) => url.includes('/plugins'))).toBe(false);
  });

  it('详情视图的空 id 按缺少标识处理，不请求列表端点', async () => {
    signIn();
    queryState.params = new URLSearchParams('view=detail&id=');
    const requested = stubApi([{ path: '/plugins', body: { items: [] } }]);
    renderWithIntl(<PluginsView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.plugins.noticeDetailIdMissing)).toBeInTheDocument();
    expect(requested.some((url) => /\/plugins\/(?:\?|$)/.test(url))).toBe(false);
  });
});
