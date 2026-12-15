import { render, screen, waitFor } from '@testing-library/react';
import { NextIntlClientProvider } from 'next-intl';
import { SWRConfig } from 'swr';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { PluginsAttentionView } from '@/components/plugins/PluginsAttentionView';
import { applyTokens, clearSession } from '@/lib/auth/session';

function jsonResponse(body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status: 200,
    headers: { 'content-type': 'application/json' },
  });
}

function requestUrl(input: RequestInfo | URL): string {
  if (typeof input === 'string') return input;
  if (input instanceof URL) return input.toString();
  return input.url;
}

function stubPendingRestart(reason: string): void {
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL) => {
      const url = requestUrl(input);
      if (url.includes('/plugins/pending-restarts')) {
        return jsonResponse([{ pluginId: 'furion-sandbox', version: '2.0.0', reason }]);
      }

      return jsonResponse([]);
    }),
  );
}

function renderView(): void {
  render(
    <NextIntlClientProvider locale="zh-CN" messages={zhCN}>
      <SWRConfig value={{ provider: () => new Map(), dedupingInterval: 0 }}>
        <PluginsAttentionView locale="zh-CN" />
      </SWRConfig>
    </NextIntlClientProvider>,
  );
}

describe('待处理面板的待重启原因', () => {
  beforeEach(() => {
    applyTokens(
      {
        accessToken: 'access-token',
        refreshToken: 'refresh-token',
        accessTokenExpiresAtUtc: new Date(Date.now() + 3_600_000).toISOString(),
      },
      'furion-identity',
    );
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    clearSession();
  });

  it('升级待重启显示升级原因而不是禁用原因', async () => {
    stubPendingRestart('upgrade');
    renderView();

    await waitFor(() => expect(screen.getByText(zhCN.plugins.attention.reasonUpgrade)).toBeInTheDocument());
    expect(screen.queryByText(zhCN.plugins.attention.reasonDisable)).not.toBeInTheDocument();
  });

  it('契约换版待重启显示契约原因而不是原始原因文本', async () => {
    stubPendingRestart('contract');
    renderView();

    await waitFor(() => expect(screen.getByText(zhCN.plugins.attention.reasonContract)).toBeInTheDocument());
    expect(screen.queryByText('contract')).not.toBeInTheDocument();
  });
});
