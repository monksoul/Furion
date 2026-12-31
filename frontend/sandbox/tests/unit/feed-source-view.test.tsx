import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { FeedSourcesView } from '@/components/plugins/FeedSourcesView';
import { useTasks } from '@/stores/tasks';
import { useUi } from '@/stores/ui';
import { usePreferences } from '@/stores/preferences';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { jsonResponse } from '../support/api';

const SOURCE = { id: 'src-1', name: '本地源', kind: 'local', location: 'C:/plugins', enabled: true };

const PACKAGE = {
  sourceId: 'src-1',
  sourceName: '本地源',
  pluginId: 'demo',
  name: 'Demo',
  description: '示例插件描述',
  author: 'Furion',
  license: 'MIT',
  tags: ['demo'],
  latestVersion: '1.0.0',
  versions: [
    {
      version: '1.0.0',
      publishedAtUtc: '2026-01-01T00:00:00Z',
      sha256: 'A'.repeat(64),
      sizeBytes: 1024,
      yanked: false,
      targetFurionVersion: '6.0',
      signed: false,
      signer: null,
    },
  ],
  iconUrl: null,
  homepage: null,
  company: '百签科技',
  repository: null,
  hasIcon: false,
  installed: false,
  installedVersion: null,
  upgradeAvailable: false,
};

const PLUGIN_ROW = {
  pluginId: 'demo',
  name: 'Demo',
  version: '1.0.0',
  state: 'enabled',
  source: 'installed',
  slot: 'plugin',
  shape: 'inProcess',
  system: false,
  iconUrl: null,
  publicPath: null,
};

const PLUGIN_DETAIL = {
  identity: {
    pluginId: 'demo',
    name: 'Demo',
    version: '1.0.0',
    state: 'enabled',
    source: 'installed',
    failure: null,
  },
  about: {
    description: null,
    author: null,
    company: null,
    contactEmail: null,
    contactUrl: null,
    license: null,
    repository: null,
    targetFurionVersion: null,
    iconUrl: null,
    homepage: null,
  },
  deployment: {
    shape: 'inProcess',
    slot: 'plugin',
    entry: null,
    system: false,
    hasFrontend: false,
    hasProcess: false,
    targetFrameworks: [],
    sharedContracts: [],
    hostAssemblies: [],
  },
  dependencies: [],
  nugetPackages: {},
  endpoints: [],
  signature: { signed: false, signer: null, fingerprint: null, signedAt: null },
  licensing: null,
};

interface RecordedRequest {
  method: string;
  url: string;
  body: string | null;
}

let requests: RecordedRequest[] = [];

function stubFeedApi(options: { sources?: unknown[]; packages?: unknown[] } = {}): void {
  requests = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      const method = init?.method ?? 'GET';
      const parsed = new URL(url, 'http://localhost');
      requests.push({ method, url, body: typeof init?.body === 'string' ? init.body : null });
      if (method === 'GET' && parsed.pathname.endsWith('/plugins/sources/search')) {
        return jsonResponse(options.packages ?? [PACKAGE]);
      }
      if (method === 'GET' && parsed.pathname.endsWith('/plugins/sources')) {
        return jsonResponse(options.sources ?? [SOURCE]);
      }
      if (method === 'POST' && parsed.pathname.endsWith('/plugins/sources/src-1/install')) {
        return jsonResponse({ plugins: ['demo'], state: 'completed' });
      }
      if (method === 'DELETE' && parsed.pathname.includes('/plugins/sources/')) {
        return new Response(null, { status: 204 });
      }
      if (method === 'POST' && parsed.pathname.endsWith('/plugins/sources')) {
        return jsonResponse({ ...SOURCE, id: 'src-2', name: '新源', location: 'https://fpkg.net/feed/index.json' });
      }
      if (parsed.pathname.endsWith('/plugins/demo')) return jsonResponse(PLUGIN_DETAIL);
      if (parsed.pathname.endsWith('/plugins/pending-restarts')) return jsonResponse([]);
      if (parsed.pathname.endsWith('/plugins/pending-cleanup')) return jsonResponse([]);
      if (parsed.pathname.endsWith('/plugins/cleanup-dead-letters')) return jsonResponse([]);
      if (parsed.pathname.endsWith('/plugins/residue')) return jsonResponse([]);
      if (method === 'GET' && parsed.pathname.endsWith('/plugins')) return jsonResponse({ items: [PLUGIN_ROW] });
      return jsonResponse({ code: 'test.not_found', detail: 'No mock for ' + method + ' ' + url }, 404);
    }),
  );
}

function renderView() {
  renderWithIntl(<FeedSourcesView />);
}

describe('插件源视图', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    useTasks.setState({ tasks: [] });
    useUi.setState({ taskTrayOpen: false });
    usePreferences.setState({ feedAllowUnsigned: false, feedConfirmSystem: false });
    window.history.replaceState(null, '', '/');
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    useTasks.setState({ tasks: [] });
    useUi.setState({ taskTrayOpen: false });
  });

  it('展示源数量、包数量与来源，点击名称打开详情弹框', async () => {
    stubFeedApi();
    renderView();

    expect(await screen.findByText('Demo')).toBeInTheDocument();
    expect(screen.getByText('1 个源')).toBeInTheDocument();
    expect(screen.getByText('1 个插件包')).toBeInTheDocument();

    await userEvent.click(screen.getByText('Demo'));
    expect(await screen.findByText('示例插件描述')).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.sources.versionsTitle)).toBeInTheDocument();
    expect(screen.getByText('百签科技')).toBeInTheDocument();
    const dialogs = screen.getAllByRole('dialog');
    const visible = dialogs.find((dialog) => dialog.hasAttribute('open'));
    expect(visible).toBeDefined();
    expect(within(visible as HTMLElement).queryByText('本地源')).not.toBeInTheDocument();
  });

  it('安装前需要确认，取消不创建任务，确认后创建任务并进入插件详情', async () => {
    stubFeedApi();
    renderView();

    expect(await screen.findByText('Demo')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.sources.install }));
    expect(await screen.findByText(zhCN.plugins.sources.confirmInstallTitle)).toBeInTheDocument();
    let alert = screen.getByText(zhCN.plugins.sources.confirmInstallTitle).closest('dialog') as HTMLElement;
    await userEvent.click(within(alert).getByRole('button', { name: zhCN.common.cancel }));
    expect(requests.some((entry) => entry.method === 'POST')).toBe(false);
    expect(useTasks.getState().tasks).toHaveLength(0);

    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.sources.install }));
    alert = (
      await screen.findByText(
        zhCN.plugins.sources.confirmInstallDescription.replace('{name}', 'Demo').replace('{version}', '1.0.0'),
      )
    ).closest('dialog') as HTMLElement;
    await userEvent.click(within(alert).getByRole('button', { name: zhCN.plugins.sources.install }));

    await waitFor(() => expect(useTasks.getState().tasks.some((task) => task.status === 'success')).toBe(true));
    const post = requests.find((entry) => entry.method === 'POST' && entry.url.includes('/install'));
    expect(post?.body).toBe(JSON.stringify({ pluginId: 'demo', version: '1.0.0' }));
    const task = useTasks.getState().tasks[0];
    expect(task?.feed).toEqual({ sourceId: 'src-1', pluginId: 'demo', version: '1.0.0' });
    await waitFor(() => expect(window.location.search).toContain('view=detail'));
    expect(window.location.search).toContain('id=demo');
  });

  it('管理源弹框中移除先弹出确认框再发送删除请求', async () => {
    stubFeedApi();
    renderView();
    await screen.findByText('Demo');

    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.sources.manage }));
    expect(await screen.findByText(zhCN.plugins.sources.manageTitle)).toBeInTheDocument();
    const manager = screen.getByText(zhCN.plugins.sources.manageTitle).closest('dialog') as HTMLElement;
    await userEvent.click(within(manager).getByRole('button', { name: zhCN.plugins.sources.delete }));

    expect(await screen.findByText(zhCN.plugins.sources.deleteTitle)).toBeInTheDocument();
    expect(requests.some((entry) => entry.method === 'DELETE')).toBe(false);
    const confirm = screen.getByText(zhCN.plugins.sources.deleteTitle).closest('dialog') as HTMLElement;
    await userEvent.click(within(confirm).getByRole('button', { name: zhCN.plugins.sources.delete }));

    await waitFor(() => expect(requests.some((entry) => entry.method === 'DELETE')).toBe(true));
    const deleted = requests.find((entry) => entry.method === 'DELETE');
    expect(deleted?.url).toContain('/plugins/sources/src-1');
  });

  it('管理源弹框可新增源并提交表单', async () => {
    stubFeedApi();
    renderView();
    await screen.findByText('Demo');

    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.sources.manage }));
    await screen.findByText(zhCN.plugins.sources.manageTitle);
    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.sources.add }));

    expect(await screen.findByText(zhCN.plugins.sources.addTitle)).toBeInTheDocument();
    const form = screen.getByText(zhCN.plugins.sources.addTitle).closest('dialog') as HTMLElement;
    const inputs = within(form).getAllByRole('textbox');
    await userEvent.type(inputs[0] as HTMLElement, '新源');
    await userEvent.type(inputs[1] as HTMLElement, 'https://fpkg.net/feed/index.json');
    await userEvent.click(within(form).getByRole('button', { name: zhCN.plugins.sources.save }));

    await waitFor(() => expect(requests.some((entry) => entry.method === 'POST')).toBe(true));
    const post = requests.find((entry) => entry.method === 'POST' && entry.url.endsWith('/plugins/sources'));
    expect(post?.body).toBe(
      JSON.stringify({ name: '新源', location: 'https://fpkg.net/feed/index.json', enabled: true }),
    );
  });
});
