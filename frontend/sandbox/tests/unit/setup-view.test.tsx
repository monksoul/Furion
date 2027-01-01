import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import en from '../../messages/en.json';
import { LoginView } from '@/components/account/LoginView';
import { SetupView } from '@/components/account/SetupView';
import { replaceLocation } from '@/components/account/navigation';
import { setupEntryHref, setupLoginHref } from '@/components/account/setup-model';
import { useSession } from '@/stores/session';
import { renderWithIntl, resetConsoleSession } from '../support/render';
import { jsonResponse, stubApi, type ApiRoute } from '../support/api';

vi.mock('@/components/account/navigation', () => ({
  assignLocation: vi.fn(),
  replaceLocation: vi.fn(),
}));

const mockedReplace = vi.mocked(replaceLocation);
const PROVIDER = {
  pluginId: 'acme-identity',
  displayName: 'Acme Identity',
  supportsChallenge: false,
  supportsSetup: true,
};
const STATUS_DONE = { initialized: true, setupRequired: false, setupAvailable: false };
const STATUS_READY = { initialized: false, setupRequired: true, setupAvailable: true };
const STATUS_NO_TOKEN = { initialized: false, setupRequired: true, setupAvailable: false };
const INITIALIZE_OK = { userId: 7, username: 'furion' };
const STATUS_PATH = '/acme-identity/setup/status';
const INITIALIZE_PATH = '/acme-identity/setup/initialize';

interface CapturedRequest {
  url: string;
  body: string | null;
}

function stubSetupApi(routes: ApiRoute[]): CapturedRequest[] {
  const captured: CapturedRequest[] = [];
  vi.stubGlobal(
    'fetch',
    vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      captured.push({ url, body: typeof init?.body === 'string' ? init.body : null });
      const route = routes.find((candidate) => url.includes(candidate.path));
      if (route === undefined) {
        return jsonResponse({ code: 'test.not_found', detail: 'No mock route for ' + url }, 404);
      }
      return jsonResponse(route.body, route.status ?? 200);
    }),
  );
  return captured;
}

function renderSetup(): void {
  renderWithIntl(<SetupView locale="zh-CN" />);
}

async function waitForForm(): Promise<void> {
  await screen.findByLabelText(/^初始化令牌/);
}

async function fillSetup(): Promise<void> {
  await userEvent.type(screen.getByLabelText(/^初始化令牌/), 'token-value');
  await userEvent.type(screen.getByLabelText(/^管理员用户名/), 'furion');
  await userEvent.type(screen.getByLabelText(/^显示名/), 'Furion Admin');
  await userEvent.type(screen.getByLabelText(/^口令/), 'Valid1!Password');
  await userEvent.type(screen.getByLabelText(/^确认口令/), 'Valid1!Password');
}

async function submitSetup(): Promise<void> {
  await userEvent.click(screen.getByRole('button', { name: zhCN.setup.submit }));
}

describe('初始化页状态', () => {
  beforeEach(() => {
    mockedReplace.mockClear();
    window.sessionStorage.clear();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    window.sessionStorage.clear();
  });

  it('已完成初始化时给出登录与总览入口', async () => {
    stubApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: STATUS_PATH, body: STATUS_DONE },
    ]);
    renderSetup();

    expect(await screen.findByText(zhCN.setup.completedTitle)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: zhCN.setup.goLogin })).toHaveAttribute('href', '/zh-CN/login/');
    expect(screen.getByRole('link', { name: zhCN.setup.goOverview })).toHaveAttribute('href', '/zh-CN/overview/');
  });

  it('没有可读令牌时提示宿主文件并可重试状态', async () => {
    const requested = stubApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: STATUS_PATH, body: STATUS_NO_TOKEN },
    ]);
    renderSetup();

    expect(await screen.findByText(zhCN.setup.tokenUnavailableTitle)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: zhCN.setup.retryStatus }));
    await waitFor(() => expect(requested.filter((url) => url.includes(STATUS_PATH)).length).toBeGreaterThan(1));
  });

  it('初始化可用时显示五个表单字段', async () => {
    stubApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: STATUS_PATH, body: STATUS_READY },
    ]);
    renderSetup();

    await waitForForm();
    expect(screen.getByLabelText(/^管理员用户名/)).toBeInTheDocument();
    expect(screen.getByLabelText(/^显示名/)).toBeInTheDocument();
    expect(screen.getByLabelText(/^口令/)).toBeInTheDocument();
    expect(screen.getByLabelText(/^确认口令/)).toBeInTheDocument();
  });

  it('初始化状态探测失败时显示错误并提供重试', async () => {
    const requested = stubApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: STATUS_PATH, body: { code: 'test.unavailable', detail: 'unavailable' }, status: 503 },
    ]);
    renderSetup();

    expect(await screen.findByText(zhCN.setup.statusErrorTitle)).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: zhCN.setup.retryStatus }));
    await waitFor(() => expect(requested.filter((url) => url.includes(STATUS_PATH)).length).toBeGreaterThan(1));
  });

  it('英文界面显示英文初始化文案', async () => {
    stubApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: STATUS_PATH, body: STATUS_READY },
    ]);
    renderWithIntl(<SetupView locale="en" />, 'en');

    expect(await screen.findByRole('heading', { level: 1 })).toHaveTextContent(en.setup.title);
    expect(await screen.findByLabelText(/^Setup token/)).toBeInTheDocument();
  });
});

describe('初始化表单校验', () => {
  beforeEach(() => {
    mockedReplace.mockClear();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('空提交时提示必填字段且不发初始化请求', async () => {
    const requested = stubApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: STATUS_PATH, body: STATUS_READY },
    ]);
    renderSetup();
    await waitForForm();

    await submitSetup();

    expect(await screen.findByText(zhCN.validation.setupTokenRequired)).toBeInTheDocument();
    expect(screen.getByText(zhCN.validation.usernameRequired)).toBeInTheDocument();
    expect(screen.getByText(zhCN.validation.passwordRequired)).toBeInTheDocument();
    expect(screen.getByText(zhCN.validation.setupConfirmPasswordRequired)).toBeInTheDocument();
    expect(requested.some((url) => url.includes(INITIALIZE_PATH))).toBe(false);
    expect(mockedReplace).not.toHaveBeenCalled();
  });

  it('两次口令不一致时提示确认口令错误', async () => {
    stubApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: STATUS_PATH, body: STATUS_READY },
    ]);
    renderSetup();
    await waitForForm();
    await fillSetup();
    await userEvent.clear(screen.getByLabelText(/^确认口令/));
    await userEvent.type(screen.getByLabelText(/^确认口令/), 'Another1!Password');
    await submitSetup();

    expect(await screen.findByText(zhCN.validation.setupPasswordMismatch)).toBeInTheDocument();
    expect(mockedReplace).not.toHaveBeenCalled();
  });

  it('用户名不符合后端规则时在字段上提示且不发初始化请求', async () => {
    const requested = stubApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: STATUS_PATH, body: STATUS_READY },
    ]);
    renderSetup();
    await waitForForm();
    await userEvent.type(screen.getByLabelText(/^初始化令牌/), 'token-value');
    await userEvent.type(screen.getByLabelText(/^管理员用户名/), '1bad');
    await userEvent.type(screen.getByLabelText(/^口令/), 'Valid1!Password');
    await userEvent.type(screen.getByLabelText(/^确认口令/), 'Valid1!Password');
    await submitSetup();

    expect(await screen.findByText(zhCN.validation.usernameFormat)).toBeInTheDocument();
    expect(requested.some((url) => url.includes(INITIALIZE_PATH))).toBe(false);
  });

  it('用户名过短时提示最少字符数', async () => {
    stubApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: STATUS_PATH, body: STATUS_READY },
    ]);
    renderSetup();
    await waitForForm();
    await userEvent.type(screen.getByLabelText(/^初始化令牌/), 'token-value');
    await userEvent.type(screen.getByLabelText(/^管理员用户名/), 'ab');
    await userEvent.type(screen.getByLabelText(/^口令/), 'Valid1!Password');
    await userEvent.type(screen.getByLabelText(/^确认口令/), 'Valid1!Password');
    await submitSetup();

    expect(await screen.findByText(zhCN.validation.usernameTooShort)).toBeInTheDocument();
  });

  it('显示名超过后端上限时提示', async () => {
    stubApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: STATUS_PATH, body: STATUS_READY },
    ]);
    renderSetup();
    await waitForForm();
    await userEvent.type(screen.getByLabelText(/^初始化令牌/), 'token-value');
    await userEvent.type(screen.getByLabelText(/^管理员用户名/), 'furion');
    await userEvent.type(screen.getByLabelText(/^显示名/), 'a'.repeat(65));
    await userEvent.type(screen.getByLabelText(/^口令/), 'Valid1!Password');
    await userEvent.type(screen.getByLabelText(/^确认口令/), 'Valid1!Password');
    await submitSetup();

    expect(await screen.findByText(zhCN.validation.displayNameTooLong)).toBeInTheDocument();
  });

  it('后端原生校验错误按字段回填提示', async () => {
    const requested = stubApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: STATUS_PATH, body: STATUS_READY },
      {
        path: INITIALIZE_PATH,
        status: 400,
        body: {
          title: 'One or more validation errors occurred.',
          status: 400,
          errors: { Username: ['The username is invalid.'] },
        },
      },
    ]);
    renderSetup();
    await waitForForm();
    await fillSetup();
    await submitSetup();

    expect(await screen.findByText(zhCN.validation.usernameFormat)).toBeInTheDocument();
    expect(mockedReplace).not.toHaveBeenCalled();
    expect(requested.some((url) => url.includes(INITIALIZE_PATH))).toBe(true);
  });
});

describe('初始化提交', () => {
  beforeEach(() => {
    mockedReplace.mockClear();
    window.sessionStorage.clear();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    window.sessionStorage.clear();
  });

  it('提交成功后写入一次性提示并跳转登录页', async () => {
    const captured = stubSetupApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: STATUS_PATH, body: STATUS_READY },
      { path: INITIALIZE_PATH, body: INITIALIZE_OK },
    ]);
    renderSetup();
    await waitForForm();
    await fillSetup();
    await submitSetup();

    await waitFor(() => expect(mockedReplace).toHaveBeenCalledWith('/zh-CN/login/'));
    expect(window.sessionStorage.getItem('furion.sandbox.flash')).toBe('auth.setupComplete');
    const initialize = captured.find((request) => request.url.includes(INITIALIZE_PATH));
    expect(initialize?.body).not.toBeNull();
    expect(JSON.parse(initialize?.body ?? '{}')).toEqual({
      token: 'token-value',
      username: 'furion',
      displayName: 'Furion Admin',
      password: 'Valid1!Password',
    });
  });

  it('令牌无效时把错误落到令牌字段并留在初始化页', async () => {
    stubApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: STATUS_PATH, body: STATUS_READY },
      {
        path: INITIALIZE_PATH,
        status: 403,
        body: {
          title: 'Forbidden',
          status: 403,
          code: 'furion-identity.setup.token_invalid',
          details: { field: 'token' },
        },
      },
    ]);
    renderSetup();
    await waitForForm();
    await fillSetup();
    await submitSetup();

    expect((await screen.findAllByText(zhCN.errors.setupTokenInvalid.message)).length).toBeGreaterThan(0);
    expect(mockedReplace).not.toHaveBeenCalled();
  });
});

describe('初始化失败文案', () => {
  beforeEach(() => {
    mockedReplace.mockClear();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('网络失败时提示无法连接宿主', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn(async (input: RequestInfo | URL) => {
        const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
        if (url.includes('/auth/providers')) return jsonResponse([PROVIDER]);
        if (url.includes(STATUS_PATH)) return jsonResponse(STATUS_READY);
        throw new TypeError('network down');
      }),
    );
    renderSetup();
    await waitForForm();
    await fillSetup();
    await submitSetup();

    expect(await screen.findByText(zhCN.errors.network.message)).toBeInTheDocument();
    expect(mockedReplace).not.toHaveBeenCalled();
  });

  it('口令策略不满足时提示并标记口令字段', async () => {
    stubApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: STATUS_PATH, body: STATUS_READY },
      {
        path: INITIALIZE_PATH,
        status: 400,
        body: {
          title: 'Bad Request',
          status: 400,
          code: 'furion-identity.user.password_policy',
          details: { field: 'password' },
        },
      },
    ]);
    renderSetup();
    await waitForForm();
    await fillSetup();
    await submitSetup();

    expect((await screen.findAllByText(zhCN.errors.passwordPolicy.message)).length).toBeGreaterThan(0);
    expect(mockedReplace).not.toHaveBeenCalled();
  });
});

describe('登录页初始化分流', () => {
  beforeEach(() => {
    mockedReplace.mockClear();
    resetConsoleSession();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    window.sessionStorage.clear();
  });

  it('需要初始化时整页跳转初始化页', async () => {
    useSession.getState().setAnonymous();
    stubApi([
      { path: '/auth/providers', body: [PROVIDER] },
      { path: STATUS_PATH, body: STATUS_READY },
    ]);
    renderWithIntl(<LoginView locale="zh-CN" />);

    await waitFor(() => expect(mockedReplace).toHaveBeenCalledWith('/zh-CN/setup/'));
  });
});

describe('初始化路由', () => {
  it('默认回跳省略查询参数', () => {
    expect(setupEntryHref('/', 'zh-CN', '/zh-CN/overview/')).toBe('/zh-CN/setup/');
  });

  it('保留站内回跳地址', () => {
    expect(setupEntryHref('/furion/', 'zh-CN', '/furion/zh-CN/plugins/')).toBe(
      '/furion/zh-CN/setup/?returnTo=%2Ffurion%2Fzh-CN%2Fplugins%2F',
    );
  });

  it('初始化页的登录入口保留回跳并拦截认证入口', () => {
    expect(setupLoginHref('/', 'zh-CN', null)).toBe('/zh-CN/login/');
    expect(setupLoginHref('/', 'zh-CN', '/zh-CN/account/')).toBe('/zh-CN/login/?returnTo=%2Fzh-CN%2Faccount%2F');
    expect(setupLoginHref('/', 'zh-CN', '/zh-CN/setup/')).toBe('/zh-CN/login/?returnTo=%2Fzh-CN%2Foverview%2F');
  });
});
