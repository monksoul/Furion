import { act, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { LoginView } from '@/components/account/LoginView';
import { assignLocation, replaceLocation } from '@/components/account/navigation';
import { renderWithIntl, resetConsoleSession } from '../support/render';
import { jsonResponse, stubApi } from '../support/api';

vi.mock('@/components/account/navigation', () => ({
  assignLocation: vi.fn(),
  replaceLocation: vi.fn(),
}));

const mockedReplace = vi.mocked(replaceLocation);
const mockedAssign = vi.mocked(assignLocation);
const FUTURE = new Date(Date.now() + 3_600_000).toISOString();

const PROVIDER = { pluginId: 'acme-sso', displayName: 'Acme SSO', supportsChallenge: false };

const LOGIN_OK = {
  tokens: {
    accessToken: 'access-token',
    refreshToken: 'refresh-token',
    accessTokenExpiresAtUtc: FUTURE,
  },
  username: 'furion',
  displayName: 'Furion Admin',
  roles: ['admin'],
};

const CURRENT_USER = {
  id: '1',
  username: 'furion',
  displayName: 'Furion Admin',
  email: null,
  roles: ['admin'],
};

async function fillCredentials(): Promise<void> {
  await userEvent.type(screen.getByLabelText(/^用户名/), 'furion');
  await userEvent.type(screen.getByLabelText(/^口令/), 'Valid1!Password');
}

async function submit(): Promise<void> {
  await userEvent.click(screen.getByRole('button', { name: zhCN.auth.signIn }));
}

describe('登录页认证方式', () => {
  beforeEach(() => {
    mockedReplace.mockClear();
    mockedAssign.mockClear();
    resetConsoleSession();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    window.localStorage.clear();
    window.sessionStorage.clear();
  });

  it('单个认证方式只显示说明，登录前不请求 /frontend 并提交到该插件路径', async () => {
    const requested = stubApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: '/auth/acme-sso/login', body: LOGIN_OK },
      { path: '/auth/me', body: CURRENT_USER },
    ]);
    renderWithIntl(<LoginView locale="zh-CN" />);

    expect(await screen.findByText('使用 Acme SSO 账号登录。')).toBeInTheDocument();
    expect(requested.some((url) => url.endsWith('/frontend'))).toBe(false);
    expect(screen.queryByRole('combobox', { name: zhCN.auth.providerLabel })).toBeNull();
    expect(screen.queryByText(zhCN.auth.sessionExpiredTitle)).toBeNull();
    expect(screen.getByText(zhCN.auth.rememberMeHint)).toBeInTheDocument();
    expect(screen.getByRole('checkbox', { name: zhCN.auth.rememberMe })).toBeInTheDocument();

    await fillCredentials();
    await submit();

    await waitFor(() => expect(mockedReplace).toHaveBeenCalledWith('/zh-CN/overview/'));
    expect(requested.some((url) => url.includes('/auth/acme-sso/login'))).toBe(true);
    expect(requested.some((url) => url.includes('furion-identity'))).toBe(false);
  });

  it('移动端显示品牌副标题，不暴露未翻译的文案键', async () => {
    vi.stubGlobal('matchMedia', (query: string) => ({
      matches: false,
      media: query,
      onchange: null,
      addEventListener: () => {},
      removeEventListener: () => {},
      addListener: () => {},
      removeListener: () => {},
      dispatchEvent: () => false,
    }));
    stubApi([{ path: '/auth/providers', body: [PROVIDER] }]);
    renderWithIntl(<LoginView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.app.tagline)).toBeInTheDocument();
    expect(screen.queryByText('auth.brandSubtitle')).toBeNull();
  });

  it('认证方式加载中显示加载状态，加载完成后显示登录标题', async () => {
    let resolveProviders: ((response: Response) => void) | null = null;
    let firstRequest = true;
    vi.stubGlobal(
      'fetch',
      vi.fn(() => {
        if (firstRequest) {
          firstRequest = false;
          return new Promise<Response>((resolve) => {
            resolveProviders = resolve;
          });
        }
        return Promise.resolve(jsonResponse({ code: 'test.setup_unsupported' }, 404));
      }),
    );
    renderWithIntl(<LoginView locale="zh-CN" />);

    expect(screen.queryByRole('heading', { level: 1 })).toBeNull();
    expect(screen.getAllByRole('status').length).toBeGreaterThan(0);

    await act(async () => {
      resolveProviders?.(jsonResponse([PROVIDER]));
    });
    expect(await screen.findByRole('heading', { level: 1 })).toHaveTextContent(zhCN.auth.title);
    expect(await screen.findByText('使用 Acme SSO 账号登录。')).toBeInTheDocument();
  });

  it('键盘聚焦登录按钮后回车即可提交', async () => {
    const requested = stubApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: '/auth/acme-sso/login', body: LOGIN_OK },
      { path: '/auth/me', body: CURRENT_USER },
    ]);
    renderWithIntl(<LoginView locale="zh-CN" />);
    await screen.findByText('使用 Acme SSO 账号登录。');
    await fillCredentials();

    screen.getByRole('button', { name: zhCN.auth.signIn }).focus();
    await userEvent.keyboard('{Enter}');

    await waitFor(() => expect(mockedReplace).toHaveBeenCalledWith('/zh-CN/overview/'));
    expect(requested.some((url) => url.includes('/auth/acme-sso/login'))).toBe(true);
  });

  it('多个认证方式时显示可选择的认证方式下拉', async () => {
    stubApi([
      {
        path: '/auth/providers',
        body: [PROVIDER, { pluginId: 'furion-identity', displayName: 'Furion Identity', supportsChallenge: false }],
      },
    ]);
    renderWithIntl(<LoginView locale="zh-CN" />);

    const selector = await screen.findByRole('combobox', { name: zhCN.auth.providerLabel });
    expect(selector).toHaveTextContent('Acme SSO');
  });

  it('跳转式认证方式不显示口令表单，点击后前往认证入口并携带回调地址', async () => {
    const provider = { ...PROVIDER, supportsChallenge: true };
    const requested = stubApi([{ path: '/auth/providers', body: [provider] }]);
    renderWithIntl(<LoginView locale="zh-CN" />);

    expect(await screen.findByText('使用 Acme SSO 账号登录。')).toBeInTheDocument();
    expect(screen.queryByLabelText(/^用户名/)).toBeNull();
    expect(screen.queryByLabelText(/^口令/)).toBeNull();
    expect(screen.getByText('将离开控制台并前往 Acme SSO 登录，完成后会回到控制台。')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: '使用 Acme SSO 登录' }));

    expect(mockedAssign).toHaveBeenCalledTimes(1);
    const target = new URL(mockedAssign.mock.calls[0]![0], 'http://localhost');
    expect(target.pathname).toBe('/auth/acme-sso/challenge');
    const callback = target.searchParams.get('returnTo');
    expect(callback).toBe('/zh-CN/login-callback/?returnTo=%2Fzh-CN%2Foverview%2F');
    expect(requested.some((url) => url.includes('/auth/acme-sso/login'))).toBe(false);
  });

  it('多个认证方式在直登与跳转表单之间切换', async () => {
    stubApi([
      {
        path: '/auth/providers',
        body: [
          { ...PROVIDER, supportsChallenge: true },
          { pluginId: 'furion-identity', displayName: 'Furion Identity', supportsChallenge: false },
        ],
      },
    ]);
    renderWithIntl(<LoginView locale="zh-CN" />);

    const selector = await screen.findByRole('combobox', { name: zhCN.auth.providerLabel });
    expect(screen.getByRole('button', { name: '使用 Acme SSO 登录' })).toBeInTheDocument();
    expect(screen.queryByLabelText(/^用户名/)).toBeNull();

    await userEvent.click(selector);
    await userEvent.click(await screen.findByRole('option', { name: 'Furion Identity' }));

    expect(screen.getByLabelText(/^用户名/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.auth.signIn })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: '使用 Acme SSO 登录' })).toBeNull();
  });

  it('没有认证方式时给出可操作说明与重试入口', async () => {
    const requested = stubApi([{ path: '/auth/providers', body: [] }]);
    renderWithIntl(<LoginView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.auth.noProvidersTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.auth.noProvidersMessage)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.retry }));
    await waitFor(() => expect(requested.filter((url) => url.includes('/auth/providers')).length).toBeGreaterThan(1));
  });

  it('认证方式读取失败时显示错误与重试', async () => {
    const requested = stubApi([
      { path: '/auth/providers', status: 503, body: { code: 'identity.unavailable', detail: 'down' } },
    ]);
    renderWithIntl(<LoginView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.errors.unavailable.message)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: zhCN.common.retry }));
    await waitFor(() => expect(requested.filter((url) => url.includes('/auth/providers')).length).toBeGreaterThan(1));
  });
});

describe('登录页失败分支', () => {
  beforeEach(() => {
    mockedReplace.mockClear();
    resetConsoleSession();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    window.sessionStorage.clear();
  });

  const CASES = [
    { name: '口令错误', status: 401, code: 'identity.invalid_credentials', message: zhCN.auth.invalidCredentials },
    { name: '触发限流', status: 429, code: 'identity.rate_limited', message: zhCN.auth.rateLimited },
    { name: '认证方式不存在', status: 404, code: 'identity.provider_missing', message: zhCN.auth.providerNotFound },
    { name: '身份插件故障', status: 502, code: 'identity.provider_faulted', message: zhCN.auth.providerFaulted },
    { name: '认证服务不可用', status: 503, code: 'identity.unavailable', message: zhCN.auth.serviceUnavailable },
    {
      name: '宿主认证码凭据错误',
      status: 401,
      code: 'authentication.invalid_credentials',
      message: zhCN.auth.invalidCredentials,
    },
    {
      name: '宿主认证码提供方故障',
      status: 502,
      code: 'authentication.provider_faulted',
      message: zhCN.auth.providerFaulted,
    },
  ] as const;

  for (const scenario of CASES) {
    it(scenario.name + '时留在登录页并给出对应文案', async () => {
      stubApi([
        { path: '/auth/providers', body: [PROVIDER] },
        { path: '/auth/acme-sso/login', status: scenario.status, body: { code: scenario.code, detail: 'rejected' } },
      ]);
      renderWithIntl(<LoginView locale="zh-CN" />);
      await screen.findByText('使用 Acme SSO 账号登录。');
      await fillCredentials();
      await submit();

      const alerts = await screen.findAllByRole('alert');
      expect(alerts.some((alert) => alert.textContent?.includes(scenario.message))).toBe(true);
      expect(mockedReplace).not.toHaveBeenCalled();
    });
  }

  it('网络中断归类为认证服务不可用', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        if (String(input).includes('/auth/providers')) return jsonResponse([PROVIDER]);
        throw new TypeError('network down');
      }),
    );
    renderWithIntl(<LoginView locale="zh-CN" />);
    await screen.findByText('使用 Acme SSO 账号登录。');
    await fillCredentials();
    await submit();

    const alerts = await screen.findAllByRole('alert');
    expect(alerts.some((alert) => alert.textContent?.includes(zhCN.auth.serviceUnavailable))).toBe(true);
  });
});

describe('登录页一次性提示', () => {
  beforeEach(() => {
    resetConsoleSession();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    window.sessionStorage.clear();
  });

  it('改密成功提示按成功语气展示且只出现一次', async () => {
    stubApi([{ path: '/auth/providers', body: [PROVIDER] }]);
    window.sessionStorage.setItem('furion.sandbox.flash', 'auth.passwordChanged');
    renderWithIntl(<LoginView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.auth.passwordChanged)).toBeInTheDocument();
    const statuses = screen.getAllByRole('status');
    expect(statuses.some((status) => status.textContent?.includes(zhCN.auth.passwordChangedDescription))).toBe(true);
    expect(window.sessionStorage.getItem('furion.sandbox.flash')).toBeNull();
  });

  it('登出失败提示按告警语气展示', async () => {
    stubApi([{ path: '/auth/providers', body: [PROVIDER] }]);
    window.sessionStorage.setItem('furion.sandbox.flash', 'auth.revokeFailed');
    renderWithIntl(<LoginView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.auth.revokeFailed)).toBeInTheDocument();
    const alerts = screen.getAllByRole('alert');
    expect(alerts.some((alert) => alert.textContent?.includes(zhCN.auth.revokeFailedDescription))).toBe(true);
  });

  it('会话过期提示由一次性标记驱动', async () => {
    stubApi([{ path: '/auth/providers', body: [PROVIDER] }]);
    window.sessionStorage.setItem('furion.sandbox.flash', 'auth.sessionExpired');
    renderWithIntl(<LoginView locale="zh-CN" />);

    expect(await screen.findByText(zhCN.auth.sessionExpiredTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.auth.sessionExpiredDescription)).toBeInTheDocument();
  });
});
