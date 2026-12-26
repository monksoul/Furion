import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import zhCN from '../../messages/zh-CN.json';
import { AccountView } from '@/components/account/AccountView';
import { assignLocation } from '@/components/account/navigation';
import { applyTokens, getRefreshTokenExpiresAt } from '@/lib/auth/session';
import { CAPABILITY_KEYS } from '@/lib/authz';
import { formatDateTime } from '@/lib/format';
import { useSession } from '@/stores/session';
import { applyTestTokens, renderWithIntl, resetConsoleSession, signIn } from '../support/render';
import { stubApi } from '../support/api';

vi.mock('@/components/account/navigation', () => ({
  assignLocation: vi.fn(),
  replaceLocation: vi.fn(),
}));

const mockedAssign = vi.mocked(assignLocation);
const FUTURE = new Date(Date.now() + 3_600_000).toISOString();
const REFRESH_EXPIRES = '2026-12-31T00:00:00Z';

describe('账户页', () => {
  beforeEach(() => {
    applyTestTokens();
    signIn();
    mockedAssign.mockClear();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    resetConsoleSession();
    window.localStorage.clear();
    window.sessionStorage.clear();
  });

  it('账户信息展示显示名、用户名、租户与刷新令牌到期', async () => {
    applyTokens(
      {
        accessToken: 'access',
        refreshToken: 'refresh',
        accessTokenExpiresAtUtc: FUTURE,
        refreshTokenExpiresAtUtc: REFRESH_EXPIRES,
      },
      'furion-identity',
    );
    renderWithIntl(<AccountView locale="zh-CN" />);

    expect(screen.getByText(zhCN.account.displayName)).toBeInTheDocument();
    expect(screen.getAllByText('Furion Admin').length).toBeGreaterThan(0);
    expect(screen.getByText('furion')).toBeInTheDocument();
    expect(screen.getByText('default')).toBeInTheDocument();
    expect(await screen.findByText(formatDateTime(REFRESH_EXPIRES, 'zh-CN'))).toBeInTheDocument();
    expect(getRefreshTokenExpiresAt()).toBe(REFRESH_EXPIRES);
  });

  it('明确说明用户与角色在访问页管理', () => {
    renderWithIntl(<AccountView locale="zh-CN" />);

    expect(screen.getByText(zhCN.account.noUserManagement)).toBeInTheDocument();
    expect(screen.getByText(zhCN.account.noUserManagementDescription)).toBeInTheDocument();
  });

  it('权限区给出授予数量摘要', () => {
    renderWithIntl(<AccountView locale="zh-CN" />);

    const total = CAPABILITY_KEYS.length;
    expect(screen.getByText(`已授予 ${total}/${total} 项能力`)).toBeInTheDocument();
  });

  it('账户没有角色时给出占位说明', () => {
    const account = signIn();
    useSession.getState().setAuthenticated({
      ...account,
      user: { ...account.user, roles: [] },
    });
    renderWithIntl(<AccountView locale="zh-CN" />);

    expect(screen.getByText(zhCN.account.noRoles)).toBeInTheDocument();
  });

  it('会话信息缺失时给出重新加载入口而不是空白页', () => {
    useSession.setState({ status: 'authenticated', account: null });
    renderWithIntl(<AccountView locale="zh-CN" />);

    expect(screen.getByRole('heading', { level: 1 })).toHaveTextContent(zhCN.account.title);
    expect(screen.getByText(zhCN.account.sessionMissingTitle)).toBeInTheDocument();
    expect(screen.getByText(zhCN.account.sessionMissingDescription)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: zhCN.account.reload })).toBeInTheDocument();
  });

  it('退出登录请求成功后清空本地会话并回到登录页', async () => {
    const requested = stubApi([{ path: '/auth/furion-identity/logout', body: null }]);
    renderWithIntl(<AccountView locale="zh-CN" />);

    await userEvent.click(screen.getByRole('button', { name: zhCN.account.signOut }));

    await waitFor(() => expect(mockedAssign).toHaveBeenCalledWith('/zh-CN/login/'));
    expect(requested.some((url) => url.includes('furion-identity/logout'))).toBe(true);
    expect(window.localStorage.getItem('furion.sandbox.refresh')).toBeNull();
    expect(useSession.getState().status).toBe('anonymous');
  });
});
