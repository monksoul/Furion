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

async function writeValue(dialog: HTMLElement, value: string): Promise<void> {
  await userEvent.type(within(dialog).getByLabelText(zhCN.runtime.newValue), value);
  await userEvent.click(within(dialog).getByRole('button', { name: zhCN.runtime.writeConfirm }));
}

describe('运行时配置写入失败语义', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn({ settingsView: true, settingsManage: true });
    queryState.params = new URLSearchParams();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('写入器不可用的 503 显示改动未应用并保留输入', async () => {
    const note = 'The runtime configuration writer is not available; the change was not applied.';
    stubSettings([
      {
        match: (call) => call.method === 'PUT',
        body: { key: 'Furion:PluginHost:InstallDirectory', changed: false, note },
        status: 503,
      },
      { match: () => true, body: SETTINGS },
    ]);
    renderConsole(<ConfigView />);

    await writeValue(await openFirstEditor(), 'keep-me');

    const liveDialog = await screen.findByRole('dialog');
    expect(await within(liveDialog).findByText(zhCN.runtime.writeNotApplied)).toBeInTheDocument();
    expect(within(liveDialog).getByText(zhCN.runtime.writeNotAppliedDescription)).toBeInTheDocument();
    expect(within(liveDialog).getByText(new RegExp(note.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')))).toBeInTheDocument();
    expect(within(liveDialog).getByLabelText(zhCN.runtime.newValue)).toHaveValue('keep-me');
  });

  it('值未变化时按 changed=false 提示未变化', async () => {
    stubSettings([
      {
        match: (call) => call.method === 'PUT',
        body: { key: 'Furion:PluginHost:InstallDirectory', changed: false, note: '' },
      },
      { match: () => true, body: SETTINGS },
    ]);
    renderConsole(<ConfigView />);

    await writeValue(await openFirstEditor(), 'same-value');
    await waitFor(() => expect(document.body.textContent).toContain(zhCN.runtime.unchanged));
  });

  it('受保护键错误沿用共享错误映射', async () => {
    stubSettings([
      {
        match: (call) => call.method === 'PUT',
        body: { code: 'configuration.protected_key', detail: 'This key is protected.' },
        status: 400,
      },
      { match: () => true, body: SETTINGS },
    ]);
    renderConsole(<ConfigView />);

    await writeValue(await openFirstEditor(), 'blocked');
    const liveDialog = await screen.findByRole('dialog');
    expect(await within(liveDialog).findByText(zhCN.errors.configProtectedKey.message)).toBeInTheDocument();
    expect(within(liveDialog).getByLabelText(zhCN.runtime.newValue)).toHaveValue('blocked');
  });

  it('有未保存修改时先确认再离开表单', async () => {
    stubSettings([{ match: () => true, body: SETTINGS }]);
    renderConsole(<ConfigView />);

    const dialog = await openFirstEditor();
    await userEvent.type(within(dialog).getByLabelText(zhCN.runtime.newValue), 'dirty');
    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.common.cancel }));

    expect(await screen.findByText(zhCN.runtime.dirtyLeave)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.confirm }));

    await waitFor(() => expect(screen.queryByText(zhCN.runtime.newValue)).toBeNull());
  });

  it('取消离开确认后保留未保存输入', async () => {
    stubSettings([{ match: () => true, body: SETTINGS }]);
    renderConsole(<ConfigView />);

    const dialog = await openFirstEditor();
    await userEvent.type(within(dialog).getByLabelText(zhCN.runtime.newValue), 'dirty');
    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.common.cancel }));

    expect(await screen.findByText(zhCN.runtime.dirtyLeave)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.cancel }));

    const reopened = await screen.findByRole('dialog');
    expect(within(reopened).getByLabelText(zhCN.runtime.newValue)).toHaveValue('dirty');
  });

  it('没有写入权限时配置只读并给出权限说明', async () => {
    signIn({ settingsView: true, settingsManage: false });
    stubSettings([{ match: () => true, body: SETTINGS }]);
    renderConsole(<ConfigView />);

    expect(await screen.findByText(zhCN.runtime.manageForbiddenHint)).toBeInTheDocument();
    const buttons = await screen.findAllByRole('button', { name: zhCN.runtime.edit });
    expect(buttons.length).toBeGreaterThan(0);
    expect(buttons[0]).toHaveAttribute('aria-disabled', 'true');
    await userEvent.click(buttons[0]!);
    expect(screen.queryByRole('dialog')).toBeNull();
  });

  it('配置读取失败时显示可重试错误', async () => {
    const calls = stubSettings([
      { match: () => true, body: { code: 'test.failure', detail: 'settings unavailable' }, status: 500 },
    ]);
    renderConsole(<ConfigView />);

    expect(await screen.findByRole('alert')).toBeInTheDocument();
    const readsBefore = calls.filter((call) => call.url.includes('/settings')).length;
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.retry }));
    await waitFor(() =>
      expect(calls.filter((call) => call.url.includes('/settings')).length).toBeGreaterThan(readsBefore),
    );
  });
});
