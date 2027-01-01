import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { TrustedAuthorsView } from '@/components/plugins/TrustedAuthorsView';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { jsonResponse } from '../support/api';

const ADMIN_FINGERPRINT = 'A'.repeat(64);
const CONFIG_FINGERPRINT = 'B'.repeat(64);

const AUTHORS = [
  { fingerprint: ADMIN_FINGERPRINT, label: '内部构建', source: 'admin', approvedBy: 'furion' },
  { fingerprint: CONFIG_FINGERPRINT, label: null, source: 'config', approvedBy: null },
];

let requests: { url: string; method: string }[] = [];

function stubAuthorsApi(): void {
  requests = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      const method = init?.method ?? 'GET';
      requests.push({ url, method });
      if (method === 'DELETE') return new Response(null, { status: 204 });
      if (method === 'POST') {
        return jsonResponse({ fingerprint: 'C'.repeat(64), label: null, source: 'admin', approvedBy: 'furion' });
      }
      return jsonResponse(AUTHORS);
    }),
  );
}

function renderView(): void {
  renderWithIntl(<TrustedAuthorsView />);
}

describe('受信作者视图', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
  });

  it('配置来源不可撤销，运行时来源可撤销', async () => {
    stubAuthorsApi();
    renderView();

    expect(await screen.findByText(ADMIN_FINGERPRINT)).toBeInTheDocument();
    const revokeButtons = screen.getAllByRole('button', { name: zhCN.plugins.trust.revoke });
    expect(revokeButtons).toHaveLength(2);
    expect(revokeButtons[0]).not.toHaveAttribute('aria-disabled', 'true');
    expect(revokeButtons[1]).toHaveAttribute('aria-disabled', 'true');
  });

  it('撤销运行时指纹需要确认并发出 DELETE 请求', async () => {
    stubAuthorsApi();
    renderView();

    const revokeButtons = await screen.findAllByRole('button', { name: zhCN.plugins.trust.revoke });
    await userEvent.click(revokeButtons[0]!);
    const dialog = await screen.findByText(zhCN.plugins.trust.revokeTitle);
    const container = dialog.closest('dialog') as HTMLElement;
    await userEvent.click(within(container).getByRole('button', { name: zhCN.plugins.trust.revoke }));

    await waitFor(() => {
      expect(requests.some((entry) => entry.method === 'DELETE' && entry.url.includes(ADMIN_FINGERPRINT))).toBe(true);
    });
  });

  it('指纹不是 64 位十六进制时前端校验拦截，不发请求', async () => {
    stubAuthorsApi();
    renderView();

    await screen.findByText(ADMIN_FINGERPRINT);
    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.trust.add }));
    const dialog = await screen.findByRole('dialog');
    await userEvent.type(within(dialog).getByRole('textbox', { name: /64 位十六进制指纹/ }), 'xyz');
    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.plugins.trust.add }));

    expect(await screen.findByText(zhCN.validation.fingerprintFormat)).toBeInTheDocument();
    expect(requests.some((entry) => entry.method === 'POST')).toBe(false);
  });

  it('无受信权限时不显示新增入口', async () => {
    signIn({ pluginsTrust: false, pluginsManage: false });
    stubAuthorsApi();
    renderView();

    expect(await screen.findByText(ADMIN_FINGERPRINT)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: zhCN.plugins.trust.add })).not.toBeInTheDocument();
  });

  it('显示受信作者数量，指纹可复制，刷新会重新读取', async () => {
    stubAuthorsApi();
    renderView();

    expect(await screen.findByText(ADMIN_FINGERPRINT)).toBeInTheDocument();
    expect(screen.getByText('2 个受信作者')).toBeInTheDocument();
    expect(screen.getAllByRole('button', { name: zhCN.plugins.trust.copyFingerprint })).toHaveLength(2);

    const before = requests.filter((entry) => entry.method === 'GET').length;
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.refresh }));
    await waitFor(() => expect(requests.filter((entry) => entry.method === 'GET').length).toBeGreaterThan(before));
  });

  it('新增时宿主 404 原样映射为未返回该指纹', async () => {
    requests = [];
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
        const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
        const method = init?.method ?? 'GET';
        requests.push({ url, method });
        if (method === 'POST') return new Response(null, { status: 404 });
        return jsonResponse(AUTHORS);
      }),
    );
    renderView();

    await screen.findByText(ADMIN_FINGERPRINT);
    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.trust.add }));
    const dialog = await screen.findByRole('dialog');
    await userEvent.type(within(dialog).getByRole('textbox', { name: /64 位十六进制指纹/ }), 'C'.repeat(64));
    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.plugins.trust.add }));

    expect(await screen.findByText(zhCN.plugins.trust.errorNotFoundTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.plugins.trust.errorNotFound)).toBeInTheDocument();
  });

  it('宿主返回原生字段校验错误时映射到指纹输入框', async () => {
    requests = [];
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
        const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
        const method = init?.method ?? 'GET';
        requests.push({ url, method });
        if (method === 'POST') {
          return jsonResponse(
            {
              title: 'One or more validation errors occurred.',
              status: 400,
              errors: { fingerprint: ['Fingerprint must contain exactly 64 hexadecimal characters.'] },
            },
            400,
          );
        }
        return jsonResponse(AUTHORS);
      }),
    );
    renderView();

    await screen.findByText(ADMIN_FINGERPRINT);
    await userEvent.click(screen.getByRole('button', { name: zhCN.plugins.trust.add }));
    const dialog = await screen.findByRole('dialog');
    const input = within(dialog).getByRole('textbox', { name: /64 位十六进制指纹/ });
    await userEvent.type(input, 'C'.repeat(64));
    await userEvent.click(within(dialog).getByRole('button', { name: zhCN.plugins.trust.add }));

    expect(await screen.findByText(zhCN.validation.fingerprintFormat)).toBeInTheDocument();
    expect(requests.some((entry) => entry.method === 'POST')).toBe(true);
  });
});
