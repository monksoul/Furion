import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { AppsView } from '@/components/apps/AppsView';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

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
  });

  afterEach(() => {
    window.localStorage.clear();
    vi.unstubAllGlobals();
    resetConsoleSession();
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

  it('插件列表失败时显示可重试错误态', async () => {
    stubApi([{ path: '/plugins', status: 500, body: { code: 'server_error', detail: 'boom' } }]);
    renderApps(null);

    expect(await screen.findByText(zhCN.errors.server.message)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.common.retry })).toBeInTheDocument();
  });
});
