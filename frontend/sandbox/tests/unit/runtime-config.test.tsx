import type { ReactNode } from 'react';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { LayerProvider } from '@astryxdesign/core/Layer';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { ConfigView } from '@/components/runtime/ConfigView';
import { applyTestTokens, resetConsoleSession, signIn } from '../support/render';

const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});

function renderConsole(ui: ReactNode) {
  return render(
    <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
      <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
        <LayerProvider>{ui}</LayerProvider>
      </SWRConfig>
    </NextIntlClientProvider>,
  );
}

const SETTINGS = {
  entries: [
    {
      key: 'Furion:PluginHost:InstallDirectory',
      value: 'furion-plugins',
      provider: 'JsonConfigurationProvider',
      isSecret: false,
      isOverridden: true,
      origin: '/srv/furion/appsettings.json',
    },
    { key: 'Furion:Identity:SigningKey', value: null, provider: 'JsonConfigurationProvider', isSecret: true },
    { key: 'Logging:LogLevel:Default', value: 'Information', provider: 'EnvironmentVariables', isSecret: false },
  ],
  storage: 'file',
};

interface RecordedCall {
  url: string;
  method: string;
  body: string | null;
}

interface StubRoute {
  match: (call: RecordedCall) => boolean;
  body: unknown;
  status?: number;
}

function stubSettings(routes: StubRoute[]): RecordedCall[] {
  const calls: RecordedCall[] = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      const call: RecordedCall = {
        url,
        method: init?.method ?? 'GET',
        body: typeof init?.body === 'string' ? init.body : null,
      };
      calls.push(call);
      const route = routes.find((candidate) => candidate.match(call));
      const body = route === undefined ? { detail: 'no mock route for ' + url } : route.body;
      const status = route === undefined ? 404 : (route.status ?? 200);
      return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } });
    }),
  );
  return calls;
}

async function openFirstEditor(): Promise<HTMLElement> {
  const buttons = await screen.findAllByRole('button', { name: zhCN.runtime.edit });
  await userEvent.click(buttons[0]!);
  return await screen.findByRole('dialog');
}

async function openEditorByKey(key: string): Promise<HTMLElement> {
  const rows = await screen.findAllByRole('row');
  const row = rows.find((candidate) => candidate.textContent?.includes(key));
  if (row === undefined) throw new Error('row not found: ' + key);
  await userEvent.click(within(row).getByRole('button', { name: zhCN.runtime.edit }));
  return await screen.findByRole('dialog');
}

async function writeValue(dialog: HTMLElement, value: string): Promise<void> {
  await userEvent.type(within(dialog).getByLabelText(zhCN.runtime.newValue), value);
  await userEvent.click(within(dialog).getByRole('button', { name: zhCN.runtime.writeConfirm }));
}

describe('运行时配置视图', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn({ settingsView: true, settingsManage: true });
    queryState.params = new URLSearchParams();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('列表只请求一次全量配置，并按顶层节分组展示条目数', async () => {
    const calls = stubSettings([{ match: () => true, body: SETTINGS }]);
    renderConsole(<ConfigView />);

    expect(await screen.findByRole('heading', { name: 'Furion' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Logging' })).toBeInTheDocument();
    expect(screen.getByText('2 条配置')).toBeInTheDocument();
    expect(screen.getByText('1 条配置')).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.configRestartHint)).toBeInTheDocument();
    expect(screen.getByText('Furion:PluginHost:InstallDirectory')).toBeInTheDocument();
    expect(screen.getByText('Logging:LogLevel:Default')).toBeInTheDocument();
    expect(screen.getByText('/srv/furion/appsettings.json')).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.overridden)).toBeInTheDocument();

    const reads = calls.filter((call) => call.method === 'GET' && call.url.includes('/settings'));
    expect(reads).toHaveLength(1);
    expect(reads[0]?.url).not.toContain('section=');
  });

  it('带 section 深链时只显示该节分组，且不追加请求', async () => {
    queryState.params = new URLSearchParams('section=Logging');
    const calls = stubSettings([{ match: () => true, body: SETTINGS }]);
    renderConsole(<ConfigView />);

    expect(await screen.findByText('Logging:LogLevel:Default')).toBeInTheDocument();
    expect(screen.queryByText('Furion:PluginHost:InstallDirectory')).toBeNull();
    expect(screen.getByText(zhCN.runtime.configRestartHint)).toBeInTheDocument();
    expect(calls.filter((call) => call.url.includes('/settings'))).toHaveLength(1);
  });

  it('未知配置节回退到全部配置并说明', async () => {
    queryState.params = new URLSearchParams('section=Ghost');
    const calls = stubSettings([
      {
        match: (call) => call.url.includes('section=Ghost'),
        body: { entries: [], storage: 'file' },
      },
      { match: () => true, body: SETTINGS },
    ]);
    renderConsole(<ConfigView />);

    expect(
      await screen.findByText(zhCN.runtime.configSectionUnknown.replace('{section}', 'Ghost')),
    ).toBeInTheDocument();
    expect(await screen.findByText('Logging:LogLevel:Default')).toBeInTheDocument();
    expect(calls.some((call) => call.url.includes('/settings') && !call.url.includes('section='))).toBe(true);
  });

  it('配置节请求返回 400 时显示可重试错误而不是未知节提示', async () => {
    queryState.params = new URLSearchParams('section=Bad');
    stubSettings([
      {
        match: (call) => call.url.includes('section=Bad'),
        body: { code: 'configuration.invalid_key', detail: 'invalid key' },
        status: 400,
      },
      { match: () => true, body: SETTINGS },
    ]);
    renderConsole(<ConfigView />);

    expect(await screen.findByText(zhCN.errors.configInvalidKey.message)).toBeInTheDocument();
    expect(screen.queryByText(zhCN.runtime.configSectionUnknown.replace('{section}', 'Bad'))).toBeNull();
  });

  it('键名搜索跨节过滤，无匹配时显示搜索空态', async () => {
    stubSettings([{ match: () => true, body: SETTINGS }]);
    renderConsole(<ConfigView />);

    await screen.findByText('Furion:PluginHost:InstallDirectory');
    await userEvent.type(screen.getByLabelText(zhCN.runtime.searchKeys), 'loglevel');
    expect(await screen.findByText('Logging:LogLevel:Default')).toBeInTheDocument();
    expect(screen.queryByText('Furion:PluginHost:InstallDirectory')).toBeNull();

    await userEvent.clear(screen.getByLabelText(zhCN.runtime.searchKeys));
    await userEvent.type(screen.getByLabelText(zhCN.runtime.searchKeys), 'missing');
    expect(await screen.findByText(zhCN.runtime.noMatchingEntries)).toBeInTheDocument();
  });

  it('机密项只显示掩码，写入框为密码框且不可回显', async () => {
    stubSettings([{ match: () => true, body: SETTINGS }]);
    renderConsole(<ConfigView />);

    await screen.findByText('Furion:Identity:SigningKey');
    expect(screen.getAllByText('••••••••').length).toBeGreaterThan(0);
    expect(screen.getAllByText(zhCN.runtime.secret).length).toBeGreaterThan(0);

    const dialog = await openEditorByKey('Furion:Identity:SigningKey');
    expect(within(dialog).getByText(zhCN.runtime.secretNotRevealable)).toBeInTheDocument();
    expect(within(dialog).getByLabelText(zhCN.runtime.newValue)).toHaveAttribute('type', 'password');
    expect(within(dialog).queryByRole('button', { name: /显示|show/i })).toBeNull();
  });

  it('已确认未配置的机密项显示未配置而不是掩码', async () => {
    const body = {
      ...SETTINGS,
      entries: [
        ...SETTINGS.entries,
        {
          key: 'Furion:Identity:UnusedKey',
          value: null,
          provider: 'JsonConfigurationProvider',
          isSecret: true,
          isConfigured: false,
        },
      ],
    };
    stubSettings([{ match: () => true, body }]);
    renderConsole(<ConfigView />);

    expect(await screen.findByText('Furion:Identity:UnusedKey')).toBeInTheDocument();
    expect(screen.getByText(zhCN.runtime.secretNotConfigured)).toBeInTheDocument();
  });

  it('写入成功后提交键与值，并按 changed/note/storage 提示', async () => {
    const note = 'The change is persisted to the file-backed configuration store and will survive a host restart.';
    const calls = stubSettings([
      {
        match: (call) => call.method === 'PUT',
        body: { key: 'Furion:PluginHost:InstallDirectory', changed: true, note },
      },
      { match: () => true, body: SETTINGS },
    ]);
    renderConsole(<ConfigView />);

    await writeValue(await openFirstEditor(), 'new-directory');

    await waitFor(() => expect(calls.some((call) => call.method === 'PUT')).toBe(true));
    const put = calls.find((call) => call.method === 'PUT');
    expect(put?.url).toContain('/settings/Furion%3APluginHost%3AInstallDirectory');
    expect(put?.body).toBe('{"value":"new-directory"}');

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    await waitFor(() =>
      expect(calls.filter((call) => call.method === 'GET' && call.url.includes('/settings')).length).toBeGreaterThan(1),
    );
    await waitFor(() => expect(document.body.textContent).toContain(zhCN.runtime.writeSuccess));
    expect(document.body.textContent).toContain(zhCN.runtime.storageFile);
    expect(document.body.textContent).toContain(note);
  });

  it('标记为机密后提交 isSecret', async () => {
    const calls = stubSettings([
      {
        match: (call) => call.method === 'PUT',
        body: { key: 'Furion:PluginHost:InstallDirectory', changed: true, note: 'written' },
      },
      { match: () => true, body: SETTINGS },
    ]);
    renderConsole(<ConfigView />);

    const dialog = await openFirstEditor();
    await userEvent.type(within(dialog).getByLabelText(zhCN.runtime.newValue), 'secret-directory');
    await userEvent.click(within(dialog).getByRole('checkbox', { name: zhCN.runtime.markSecret }));
    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.runtime.writeConfirm }));

    await waitFor(() => expect(calls.some((call) => call.method === 'PUT')).toBe(true));
    expect(calls.find((call) => call.method === 'PUT')?.body).toBe('{"value":"secret-directory","isSecret":true}');
  });

  it('内存存储写入成功时提示重启后丢失', async () => {
    const note = 'The change is stored in memory only and will be lost when the host restarts.';
    stubSettings([
      {
        match: (call) => call.method === 'PUT',
        body: { key: 'Furion:PluginHost:InstallDirectory', changed: true, note },
      },
      { match: () => true, body: { ...SETTINGS, storage: 'memory' } },
    ]);
    renderConsole(<ConfigView />);

    await writeValue(await openFirstEditor(), 'volatile-value');
    await waitFor(() => expect(document.body.textContent).toContain(zhCN.runtime.storageMemory));
    expect(document.body.textContent).toContain(note);
  });

  it('留空提交不做任何修改，也不发写入请求', async () => {
    const calls = stubSettings([{ match: () => true, body: SETTINGS }]);
    renderConsole(<ConfigView />);

    const dialog = await openFirstEditor();
    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.runtime.writeConfirm }));

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    expect(calls.some((call) => call.method === 'PUT')).toBe(false);
    await waitFor(() => expect(document.body.textContent).toContain(zhCN.runtime.writeNoChange));
  });

  it('勾选移除后提交 null 表示删除该键', async () => {
    const calls = stubSettings([
      {
        match: (call) => call.method === 'PUT',
        body: { key: 'Furion:PluginHost:InstallDirectory', changed: true, note: 'removed' },
      },
      { match: () => true, body: SETTINGS },
    ]);
    renderConsole(<ConfigView />);

    const dialog = await openFirstEditor();
    await userEvent.click(within(dialog).getByRole('checkbox', { name: zhCN.runtime.removeValue }));
    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.runtime.writeConfirm }));

    await waitFor(() => expect(calls.some((call) => call.method === 'PUT')).toBe(true));
    expect(calls.find((call) => call.method === 'PUT')?.body).toBe('{"value":null}');
  });
});
