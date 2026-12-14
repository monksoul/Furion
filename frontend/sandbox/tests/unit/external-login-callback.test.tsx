import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { ExternalLoginCallbackView } from '@/components/account/ExternalLoginCallbackView';
import { replaceLocation } from '@/components/account/navigation';
import { getAccessToken, getProvider } from '@/lib/auth/session';
import { renderWithIntl, resetConsoleSession } from '../support/render';
import { stubApi } from '../support/api';

vi.mock('@/components/account/navigation', () => ({
  assignLocation: vi.fn(),
  replaceLocation: vi.fn(),
}));

const queryState = vi.hoisted(() => ({ params: new URLSearchParams() }));

vi.mock('@/lib/query', async (importOriginal) => {
  const actual = await importOriginal<typeof import('@/lib/query')>();
  return { ...actual, useQueryParams: () => queryState.params };
});

const mockedReplace = vi.mocked(replaceLocation);
const FUTURE = new Date(Date.now() + 3_600_000).toISOString();

const LOGIN_OK = {
  tokens: {
    accessToken: 'sso-access-token',
    refreshToken: 'sso-refresh-token',
    accessTokenExpiresAtUtc: FUTURE,
  },
  username: 'sso-user',
  displayName: 'SSO User',
  roles: ['admin'],
};

const CURRENT_USER = {
  id: '2',
  username: 'sso-user',
  displayName: 'SSO User',
  email: null,
  roles: ['admin'],
};

describe('外部登录回调页', () => {
  beforeEach(() => {
    mockedReplace.mockClear();
    queryState.params = new URLSearchParams(
      'provider=acme-sso&code=one-time-code&returnTo=%2Fzh-CN%2Fplugins%2F%3Fview%3Ddetail%26id%3Ddemo',
    );
    resetConsoleSession();
    window.history.replaceState({}, '', '/');
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    window.sessionStorage.clear();
    window.history.replaceState({}, '', '/');
  });

  it('用一次性完成码兑换会话后回到原目标', async () => {
    let exchangeBody: string | null = null;
    const requested: string[] = [];
    const realFetch = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = typeof input === 'string' ? input : input.toString();
      requested.push(url);
      if (url.includes('/auth/acme-sso/exchange')) {
        exchangeBody = typeof init?.body === 'string' ? init.body : null;
        return new Response(JSON.stringify(LOGIN_OK), {
          status: 200,
          headers: { 'content-type': 'application/json' },
        });
      }
      return new Response(JSON.stringify(CURRENT_USER), {
        status: 200,
        headers: { 'content-type': 'application/json' },
      });
    });
    vi.stubGlobal('fetch', realFetch);

    renderWithIntl(<ExternalLoginCallbackView locale="zh-CN" />);

    await waitFor(() => expect(mockedReplace).toHaveBeenCalledWith('/zh-CN/plugins/?view=detail&id=demo'));
    expect(exchangeBody).toBe(JSON.stringify({ code: 'one-time-code' }));
    expect(getAccessToken()).toBe('sso-access-token');
    expect(getProvider()).toBe('acme-sso');
    expect(requested.some((url) => url.endsWith('/auth/me'))).toBe(true);
    expect(screen.getByRole('heading', { name: zhCN.auth.callbackTitle })).toBeInTheDocument();
  });

  it('缺少完成码时给出重新登录入口且不请求兑换', async () => {
    queryState.params = new URLSearchParams('provider=acme-sso');
    const requested = stubApi([]);
    renderWithIntl(<ExternalLoginCallbackView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.auth.callbackMissing)).toBeInTheDocument();
    expect(requested.some((url) => url.includes('/exchange'))).toBe(false);
    await userEvent.click(screen.getByRole('button', { name: zhCN.auth.backToSignIn }));
    expect(mockedReplace).toHaveBeenCalledWith('/zh-CN/login/?returnTo=%2Fzh-CN%2Foverview%2F');
  });

  it('完成码过期时显示服务端错误并允许重试', async () => {
    const requested = stubApi([
      {
        path: '/auth/acme-sso/exchange',
        status: 400,
        body: { code: 'authentication.exchange_invalid', detail: 'expired' },
      },
    ]);
    renderWithIntl(<ExternalLoginCallbackView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.errors.authExchangeInvalid.message)).toBeInTheDocument();
    expect(mockedReplace).not.toHaveBeenCalled();
    await userEvent.click(screen.getByRole('button', { name: zhCN.auth.callbackRetry }));
    await waitFor(() => expect(requested.filter((url) => url.includes('/exchange')).length).toBeGreaterThan(1));
  });

  it('外部回跳地址回退到总览页', async () => {
    queryState.params = new URLSearchParams(
      'provider=acme-sso&code=one-time-code&returnTo=https%3A%2F%2Fevil.example%2Fphish',
    );
    stubApi([
      { path: '/auth/acme-sso/exchange', body: LOGIN_OK },
      { path: '/auth/me', body: CURRENT_USER },
    ]);
    renderWithIntl(<ExternalLoginCallbackView locale="zh-CN" />);

    await waitFor(() => expect(mockedReplace).toHaveBeenCalledWith('/zh-CN/overview/'));
  });
});
