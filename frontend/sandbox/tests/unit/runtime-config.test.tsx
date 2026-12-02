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

/** 地址查询串由用例控制，组件其余 query 能力保持真实实现。 */
const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));
vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});

/** 用中英文案、独立 SWR 缓存与 Astryx 层级容器渲染组件。 */
function renderConsole(ui: ReactNode) {
  return render(
    <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
      <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
        <LayerProvider>{ui}</LayerProvider>
      </SWRConfig>
    </NextIntlClientProvider>
  );
}

const SETTINGS = {
  entries: [
    { key: 'Furion:PluginHost:InstallDirectory', value: 'furion-plugins', provider: 'JsonConfigurationProvider', isSecret: false },
    { key: 'Furion:Identity:SigningKey', value: null, provider: 'JsonConfigurationProvider', isSecret: true },
    { key: 'Logging:LogLevel:Default', value: 'Information', provider: 'EnvironmentVariables', isSecret: false }
  ],
  storage: 'file'
};

/** 一次被记录的模拟请求。 */
interface RecordedCall {
  /** 请求地址。 */
  url: string;
  /** 请求方法，缺省按 GET。 */
  method: string;
  /** 请求体原文，没有请求体时为 null。 */
  body: string | null;
}

/** 一条按声明顺序匹配的模拟响应。 */
interface StubRoute {
  /** 判断该路由是否处理这次请求。 */
  match: (call: RecordedCall) => boolean;
  /** 响应体。 */
  body: unknown;
  /** 响应状态码，缺省 200。 */
  status?: number;
}

/** 记录请求方法、地址与请求体的模拟 API。 */
function stubSettings(routes: StubRoute[]): RecordedCall[] {
  const calls: RecordedCall[] = [];
  vi.stubGlobal('fetch', vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
    const call: RecordedCall = { url, method: init?.method ?? 'GET', body: typeof init?.body === 'string' ? init.body : null };
    calls.push(call);
    const route = routes.find((candidate) => candidate.match(call));
    const body = route === undefined ? { detail: 'no mock route for ' + url } : route.body;
    const status = route === undefined ? 404 : route.status ?? 200;
    return new Response(JSON.stringify(body), { status, headers: { 'content-type': 'application/json' } });
  }));
  return calls;
}

/** 打开第一行的写入对话框。 */
async function openFirstEditor(): Promise<HTMLElement> {
  const buttons = await screen.findAllByRole('button', { name: zhCN.runtime.edit });
  await userEvent.click(buttons[0]!);
  return await screen.findByRole('dialog');
}

/** 打开指定键所在行的写入对话框。 */
async function openEditorByKey(key: string): Promise<HTMLElement> {
  const rows = await screen.findAllByRole('row');
  const row = rows.find((candidate) => candidate.textContent?.includes(key));
  if (row === undefined) throw new Error('row not found: ' + key);
  await userEvent.click(within(row).getByRole('button', { name: zhCN.runtime.edit }));
  return await screen.findByRole('dialog');
}

/** 填写新值并提交写入。 */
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
      { match: (call) => call.url.includes('section=Ghost'), body: { code: 'configuration.invalid_key', detail: 'unknown section' }, status: 400 },
      { match: () => true, body: SETTINGS }
    ]);
    renderConsole(<ConfigView />);

    expect(await screen.findByText(zhCN.runtime.configSectionUnknown.replace('{section}', 'Ghost'))).toBeInTheDocument();
    expect(await screen.findByText('Logging:LogLevel:Default')).toBeInTheDocument();
    expect(calls.some((call) => call.url.includes('/settings') && !call.url.includes('section='))).toBe(true);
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

  it('写入成功后提交键与值，并按 changed/note/storage 提示', async () => {
    const note = 'The change is persisted to the file-backed configuration store and will survive a host restart.';
    const calls = stubSettings([
      { match: (call) => call.method === 'PUT', body: { key: 'Furion:PluginHost:InstallDirectory', changed: true, note } },
      { match: () => true, body: SETTINGS }
    ]);
    renderConsole(<ConfigView />);

    await writeValue(await openFirstEditor(), 'new-directory');

    await waitFor(() => expect(calls.some((call) => call.method === 'PUT')).toBe(true));
    const put = calls.find((call) => call.method === 'PUT');
    expect(put?.url).toContain('/settings/Furion%3APluginHost%3AInstallDirectory');
    expect(put?.body).toBe('{"value":"new-directory"}');

    await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
    await waitFor(() => expect(calls.filter((call) => call.method === 'GET' && call.url.includes('/settings')).length).toBeGreaterThan(1));
    await waitFor(() => expect(document.body.textContent).toContain(zhCN.runtime.writeSuccess));
    expect(document.body.textContent).toContain(zhCN.runtime.storageFile);
    expect(document.body.textContent).toContain(note);
  });

  it('内存存储写入成功时提示重启后丢失', async () => {
    const note = 'The change is stored in memory only and will be lost when the host restarts.';
    stubSettings([
      { match: (call) => call.method === 'PUT', body: { key: 'Furion:PluginHost:InstallDirectory', changed: true, note } },
      { match: () => true, body: { ...SETTINGS, storage: 'memory' } }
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
      { match: (call) => call.method === 'PUT', body: { key: 'Furion:PluginHost:InstallDirectory', changed: true, note: 'removed' } },
      { match: () => true, body: SETTINGS }
    ]);
    renderConsole(<ConfigView />);

    const dialog = await openFirstEditor();
    await userEvent.click(within(dialog).getByRole('checkbox', { name: zhCN.runtime.removeValue }));
    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.runtime.writeConfirm }));

    await waitFor(() => expect(calls.some((call) => call.method === 'PUT')).toBe(true));
    expect(calls.find((call) => call.method === 'PUT')?.body).toBe('{"value":null}');
  });
});
