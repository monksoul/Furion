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
});
